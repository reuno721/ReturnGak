using System;
using System.Collections.Generic;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace ReturnBell
{
    // A Stop handler gets its input through stdin. Ignore all prompt and response fields.
    [DataContract]
    internal sealed class StopInput
    {
        [DataMember(Name="hookEventName")] public string Event {get;set;}
        [DataMember(Name="conversationId")] public string Chat {get;set;}
        [DataMember(Name="rootConversationId")] public string Root {get;set;}
        [DataMember(Name="terminationReason")] public string Reason {get;set;}
        [DataMember(Name="fullyIdle")] public bool? Idle {get;set;}
        [DataMember(Name="error")] public string Error {get;set;}
        internal StopCode Classify(out Guid id)
        {
            if(!Guid.TryParse(Chat,out id) || Event!="Stop") return StopCode.Invalid;
            if(!string.IsNullOrEmpty(Root) && (!Guid.TryParse(Root,out var parent) || parent!=id)) return StopCode.Child;
            if(Idle==false) return StopCode.Busy;
            if(!string.IsNullOrEmpty(Error)) return StopCode.Error;
            switch(Reason)
            {
                case "NO_TOOL_CALL": return StopCode.Answer;
                case "TERMINAL_STEP_TYPE": return StopCode.Terminal;
                case "USER_CANCELED": return StopCode.Cancel;
                case "ERROR": return StopCode.Error;
                default:return StopCode.Other;
            }
        }
    }
    internal enum StopCode { Invalid, Answer, Terminal, Busy, Child, Cancel, Error, Other }

    // Short-lived local, per-login memory queue. No server, transcript or event file.
    internal sealed class AgBridge:IDisposable
    {
        static string Key=>Desktop.InstanceKey+".Antigravity1";
        const int Limit=32, Entry=32, Start=64;
        readonly MemoryMappedFile map;
        readonly MemoryMappedViewAccessor data;
        long cursor;

        internal AgBridge(string key=null)
        {
            map=MemoryMappedFile.CreateOrOpen(key??Key,Start+Entry*Limit);
            data=map.CreateViewAccessor();
            cursor=data.ReadInt64(0);
        }
        internal static int Receive()=>Receive(Key,Console.OpenStandardInput());
        internal static int Receive(string key,Stream input)
        {
            try
            {
                using(var m=MemoryMappedFile.OpenExisting(key))
                using(var v=m.CreateViewAccessor())
                {
                    var code=StopCode.Invalid;
                    Guid id=Guid.Empty;
                    bool? idle=null;
                    try
                    {
                        var d=new DataContractJsonSerializer(typeof(StopInput));
                        var h=(StopInput)d.ReadObject(input);
                        code=h.Classify(out id);idle=h.Idle;
                    }
                    catch(SerializationException) {}
                    using(var guard=new Mutex(false,key+".write"))
                    {
                        try {if(!guard.WaitOne(500))return 0;} catch(AbandonedMutexException){}
                        try
                        {
                            long slot=v.ReadInt64(0);
                            long offset=Start+slot%Limit*Entry;
                            v.WriteArray(offset,id.ToByteArray(),0,16);
                            v.Write(offset+16,DateTime.UtcNow.Ticks);
                            v.Write(offset+24,(int)code);
                            v.Write(offset+28,idle.HasValue?(idle.Value?1:0):-1);
                            Thread.MemoryBarrier();
                            v.Write(0,slot+1);
                        }
                        finally {guard.ReleaseMutex();}
                    }
                }
            }
            catch(Exception) { /* Missing listener or invalid data must never affect Antigravity. */ }
            return 0;
        }
        internal void Drain(Action<Signal> accept)
        {
            long count=data.ReadInt64(0);
            cursor=Math.Max(cursor,count-Limit);
            while(cursor<count)
            {
                long offset=Start+(cursor++%Limit)*Entry;
                var bytes=new byte[16];data.ReadArray(offset,bytes,0,16);
                var chat=new Guid(bytes);
                long ticks=data.ReadInt64(offset+16);
                var code=(StopCode)data.ReadInt32(offset+24);
                if(ticks<0 || ticks>DateTime.MaxValue.Ticks) continue;
                DateTime at=new DateTime(ticks,DateTimeKind.Utc);
                bool success=code==StopCode.Answer || code==StopCode.Terminal;
                if(success || code==StopCode.Cancel || code==StopCode.Error)
                    accept(new Signal(chat,Guid.NewGuid(),at,success?SignalKind.Complete:
                        code==StopCode.Cancel?SignalKind.Cancel:SignalKind.Error));
                data.Write(16,ticks);
                data.Write(24,(int)code);
                data.Write(28,data.ReadInt32(offset+28));
                data.Write(8,cursor);
            }
        }
        internal void SchedulerCount(int count){data.Write(32,count);}
        internal static string Diagnostic()
        {
            using(var m=MemoryMappedFile.OpenExisting(Key,MemoryMappedFileRights.Read))
            using(var v=m.CreateViewAccessor(0,0,MemoryMappedFileAccess.Read))
                return string.Format("Stop={0}, received={1}, last={2}, idle={3}, scheduled={4}, time={5}",
                    v.ReadInt64(0),v.ReadInt64(8),(StopCode)v.ReadInt32(24),v.ReadInt32(28),v.ReadInt32(32),
                    new DateTime(v.ReadInt64(16),DateTimeKind.Utc).ToLocalTime().ToString("HH:mm:ss.fff"));
        }
        public void Dispose(){data.Dispose();map.Dispose();}
    }

    internal static class AgHooks
    {
        const string Name="returnbell-desktop";
        internal static string PathName=>Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".gemini","config","hooks.json");
        static readonly UTF8Encoding Utf=new UTF8Encoding(false);
        internal static void Set(bool on,string path=null,string exe=null)
        {
            path=path??PathName;exe=exe??System.Windows.Forms.Application.ExecutablePath;
            if(exe.IndexOfAny(new[]{'%','!','"','\r','\n'})>=0) throw new IOException("Unsupported path");
            string command="if exist \""+exe+"\" \""+exe+"\" --ag-stop";
            var json=new JavaScriptSerializer();
            bool exists=File.Exists(path);
            if(!exists&&!on) return;
            string before=exists?File.ReadAllText(path,Encoding.UTF8):"{}";
            var obj=json.Deserialize<Dictionary<string,object>>(before);
            if(obj==null) throw new IOException("Cannot read hooks");
            if(obj.TryGetValue(Name,out var prior))
            {
                var previous=json.Serialize(prior);
                if(!previous.Contains("--ag-stop")) throw new IOException("Hook name in use");
                if(!on && previous.IndexOf(json.Serialize(command),StringComparison.Ordinal)<0) return;
            }
            else if(!on) return;
            if(on) obj[Name]=new {Stop=new[]{new {type="command",command=command,timeout=4}}};
            else obj.Remove(Name);
            string after=json.Serialize(obj);
            if(before==after) return;
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
            try
            {
                File.WriteAllText(tmp,after,Utf);
                if(exists)
                {
                    if(File.ReadAllText(path,Encoding.UTF8)!=before)throw new IOException("Concurrent edit");
                    File.Replace(tmp,path,null);
                }
                else File.Move(tmp,path);
            }
            finally { if(File.Exists(tmp))File.Delete(tmp); }
        }
    }
}
