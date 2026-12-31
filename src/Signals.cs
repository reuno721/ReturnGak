using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace ReturnBell
{
    internal enum SignalKind { Start, Complete, Abort, Cancel, Error }
    internal sealed class Signal
    {
        internal readonly Guid Thread, Turn;
        internal readonly DateTime Utc;
        internal readonly SignalKind Kind;
        internal Signal(Guid thread, Guid turn, DateTime utc, SignalKind kind)
        { Thread = thread; Turn = turn; Utc = utc; Kind = kind; }
    }

    // Only structural fields at the beginning of a Codex Desktop record are relevant.
    // Never deserialize messages, or keep the original line in the event queue.
    internal sealed class SessionCursor
    {
        static readonly Regex Origin = new Regex(@"""originator""\s*:\s*""Codex Desktop""");
        static readonly Regex Desktop = new Regex(@"""thread_source""\s*:\s*""user""");
        static readonly Regex CreatedChat = new Regex(@"""thread_source""\s*:\s*""agent_created_thread""");
        static readonly Regex ThreadId = new Regex(@"""id""\s*:\s*""([0-9a-fA-F-]{36})""");
        static readonly Regex Event = new Regex(
            @"^\s*\{\s*""timestamp""\s*:\s*""([^""]{10,40})""\s*,\s*(?:""ordinal""\s*:\s*\d+\s*,\s*)?""type""\s*:\s*""event_msg""\s*,\s*""payload""\s*:\s*\{\s*""type""\s*:\s*""(task_started|task_complete|turn_aborted|task_aborted)""",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);
        static readonly Regex TurnId = new Regex(@"""turn_id""\s*:\s*""([0-9a-fA-F-]{36})""");
        static readonly Regex RootId = new Regex(@"""root_turn_id""\s*:\s*""([0-9a-fA-F-]{36})""");
        static readonly byte[] Complete = Encoding.ASCII.GetBytes("task_complete");
        static readonly byte[] Start = Encoding.ASCII.GetBytes("task_started");
        static readonly byte[] Abort = Encoding.ASCII.GetBytes("_aborted");
        static readonly byte[] Body = Encoding.ASCII.GetBytes(@"""last_agent_message""");
        static readonly byte[] Instructions = Encoding.ASCII.GetBytes(@"""base_instructions""");

        readonly byte[] head = new byte[640];
        int used;
        bool ready, rejected, skip, createdChat;
        long offset;
        Guid thread;
        internal DateTime Seen;
        internal long Position { get { return offset; } }

        static int Find(byte[] a, int length, byte[] needle)
        {
            int i=0;
            while (i <= length-needle.Length)
            {
                i=Array.IndexOf(a,needle[0],i,length-i-needle.Length+1);
                if (i<0) break;
                int j=1;
                while(j<needle.Length && a[i+j]==needle[j]) ++j;
                if(j==needle.Length) return i;
                ++i;
            }
            return -1;
        }

        bool Open(FileStream f, bool replay)
        {
            byte[] header = new byte[16384];
            int n=f.Read(header,0,header.Length);
            int end=Find(header,n,Instructions);
            int newline=Array.IndexOf(header,(byte)10,0,n);
            if(newline>=0 && (end<0 || newline<end)) end=newline;
            if(end<0 && n<header.Length) return false; // metadata line still being written
            string meta=Encoding.ASCII.GetString(header,0,end<0?n:end);
            Array.Clear(header,0,n);
            Match id=ThreadId.Match(meta);
            // A separate sidebar chat can have the initiating conversation's root_turn_id.
            // Only its own desktop session is eligible. Nested subagent files stay excluded.
            createdChat=CreatedChat.IsMatch(meta);
            if(!meta.Contains(@"""session_meta""") || !Origin.IsMatch(meta)
                || (!Desktop.IsMatch(meta) && !createdChat && meta.Contains(@"""thread_source"""))
                || meta.Contains(@"""subagent""") || !id.Success || !Guid.TryParse(id.Groups[1].Value,out thread))
            { rejected=true; return false; }
            // A running conversation can predate the app by months. Only examine its tail
            // on the first change, and ignore records from before this process started.
            offset=replay?0:Math.Max(0,f.Length-2L*1024*1024);
            skip=offset>0;
            ready=true;
            return true;
        }

        void Take(DateTime since, Action<Signal> emit)
        {
            if (skip || used<60 ||
                (Find(head,used,Complete)<0 && Find(head,used,Start)<0 && Find(head,used,Abort)<0)) return;
            int cut=Find(head,used,Body);
            string s=Encoding.ASCII.GetString(head,0,cut<0?used:cut);
            Match ev=Event.Match(s);
            if(!ev.Success) return;
            DateTimeOffset when;
            if(!DateTimeOffset.TryParse(ev.Groups[1].Value,CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal|DateTimeStyles.AdjustToUniversal,out when) || when.UtcDateTime<since) return;
            Guid turn,root;
            if(!Guid.TryParse(TurnId.Match(s).Groups[1].Value,out turn)) return;
            Match r=RootId.Match(s);
            if(r.Success && (!Guid.TryParse(r.Groups[1].Value,out root) || (!createdChat && root!=turn))) return;
            var kind=ev.Groups[2].Value=="task_complete"?SignalKind.Complete:
                ev.Groups[2].Value=="task_started"?SignalKind.Start:SignalKind.Abort;
            emit(new Signal(thread,turn,when.UtcDateTime,kind));
        }

        internal void Read(string file, DateTime since, byte[] buffer, Action<Signal> emit, bool replay=false)
        {
            Seen=DateTime.UtcNow;
            if(rejected) return;
            using(var f=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete,4096,FileOptions.SequentialScan))
            {
                if(f.Length<offset)
                { used=0; ready=false; offset=0; Array.Clear(head,0,head.Length); }
                if(!ready && !Open(f,replay)) return;
                f.Position=offset;
                long limit=f.Length;
                while(offset<limit)
                {
                    int n=f.Read(buffer,0,(int)Math.Min(buffer.Length,limit-offset));
                    if(n<=0) break;
                    for(int i=0; i<n;)
                    {
                        int e=Array.IndexOf(buffer,(byte)10,i,n-i);
                        int amount=Math.Min((e<0?n:e)-i,head.Length-used);
                        if(amount>0 && !skip) { Buffer.BlockCopy(buffer,i,head,used,amount); used+=amount; }
                        if(e<0) break;
                        Take(since,emit);
                        Array.Clear(head,0,used);
                        used=0; skip=false; i=e+1;
                    }
                    offset+=n;
                    Array.Clear(buffer,0,n);
                }
            }
        }
    }

    internal sealed class SessionFeed : IDisposable
    {
        internal static string DefaultRoot
        {
            get
            {
                string home=Environment.GetEnvironmentVariable("CODEX_HOME");
                if(string.IsNullOrWhiteSpace(home)) home=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".codex");
                return Path.Combine(home,"sessions");
            }
        }
        readonly string root;
        readonly DateTime since = DateTime.UtcNow;
        readonly ConcurrentDictionary<string,byte> pending =
            new ConcurrentDictionary<string,byte>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string,SessionCursor> cursors = new Dictionary<string,SessionCursor>(StringComparer.OrdinalIgnoreCase);
        readonly byte[] buffer = new byte[65536];
        readonly Thread worker;
        readonly AutoResetEvent wake = new AutoResetEvent(false);
        readonly Action<Signal> send;
        volatile bool done, repair;
        internal volatile bool Watching, ReadError;
        internal SessionFeed(string directory,Action<Signal> onSignal)
        {
            root=directory; send=onSignal;
            worker=new Thread(Run){IsBackground=true,Name="Completion events"};
            worker.Start();
        }
        void Dirty(object sender, FileSystemEventArgs e)
        {
            if(done) return;
            if(e.Name!=null && e.Name.EndsWith(".jsonl",StringComparison.OrdinalIgnoreCase)) pending[e.FullPath]=0;
            else if(e.ChangeType==WatcherChangeTypes.Created || e.ChangeType==WatcherChangeTypes.Renamed) repair=true;
            wake.Set();
        }
        internal void Recover() { repair=true; wake.Set(); }

        // Directory metadata is used for recovery only. Never replay previous runs.
        void CatchUp(DateTime after)
        {
            foreach(var file in new DirectoryInfo(root).EnumerateFiles("rollout-*.jsonl",SearchOption.AllDirectories))
            {
                if(done) break;
                if(file.LastWriteTimeUtc>=after) pending.TryAdd(file.FullName,0);
            }
            foreach(string key in cursors.Where(c=>c.Value.Seen<DateTime.UtcNow.AddHours(-2)).Select(c=>c.Key).ToArray())
                cursors.Remove(key);
        }
        void Drain()
        {
            foreach(string file in pending.Keys.ToArray())
            {
                byte attempts;
                if(done || !pending.TryRemove(file,out attempts)) continue;
                try
                {
                    if (!Path.GetFileName(file).StartsWith("rollout-",StringComparison.OrdinalIgnoreCase)) continue;
                    if ((File.GetAttributes(file)&FileAttributes.ReparsePoint)!=0) continue;
                    SessionCursor cursor;
                    if(!cursors.TryGetValue(file,out cursor)) cursors[file]=cursor=new SessionCursor();
                    cursor.Read(file,since,buffer,send);
                    ReadError=false;
                }
                catch(FileNotFoundException) { cursors.Remove(file); }
                catch(DirectoryNotFoundException) { cursors.Remove(file); }
                catch(Exception e) when(e is IOException || e is UnauthorizedAccessException)
                {
                    if(attempts<4) pending.TryAdd(file,(byte)(attempts+1));
                    else ReadError=true;
                }
            }
        }

        void Run()
        {
            DateTime lastScan=since;
            while(!done)
            {
                try
                {
                    using(var watch=new FileSystemWatcher(root))
                    {
                        watch.IncludeSubdirectories=true;
                        watch.NotifyFilter=NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size | NotifyFilters.DirectoryName;
                        watch.InternalBufferSize=32768;
                        watch.Created+=Dirty; watch.Changed+=Dirty; watch.Renamed+=Dirty;
                        bool broken=false;
                        watch.Error+=(s,e)=>{ Volatile.Write(ref broken,true); wake.Set(); };
                        watch.EnableRaisingEvents=true;
                        Watching=true;
                        repair=true;
                        while(!done && !Volatile.Read(ref broken))
                        {
                            if(repair || DateTime.UtcNow-lastScan>=TimeSpan.FromMinutes(1))
                            {
                                repair=false;
                                var now=DateTime.UtcNow;
                                CatchUp(lastScan.AddSeconds(-1));
                                lastScan=now;
                            }
                            Drain();
                            if(wake.WaitOne(pending.IsEmpty?1500:250) && !done) Thread.Sleep(80);
                        }
                    }
                }
                catch(Exception e) when(e is IOException || e is UnauthorizedAccessException || e is ArgumentException) {}
                Watching=false;
                if(!done) wake.WaitOne(4000);
            }
        }
        public void Dispose()
        {
            done=true; wake.Set();
            worker.Join(800);
        }
    }
}
