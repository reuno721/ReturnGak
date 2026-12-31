using System;
using System.Globalization;
using System.IO;
using System.Text;

using static ReturnBell.Lang;

namespace ReturnBell
{
    // Called only for transitions on the dispatcher thread. Keep the current and one previous file.
    internal sealed class ActivityLog
    {
        const int Limit=256*1024;
        readonly string folder;
        internal readonly string FileName;
        internal ActivityLog(string directory=null)
        {
            folder=directory??Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"ReturnBell");
            FileName=Path.Combine(folder,"activity.log");
        }
        static bool StorageFailure(Exception e)=>e is IOException || e is UnauthorizedAccessException ||
            e is System.Security.SecurityException || e is NotSupportedException;
        internal bool Ensure()
        {
            try
            {
                Directory.CreateDirectory(folder);
                if(!File.Exists(FileName))File.AppendAllText(FileName,"",Encoding.UTF8);
                return true;
            }
            catch(Exception e) when(StorageFailure(e)){return false;}
        }
        internal void Write(Mode source,string message)
        {
            string line=DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss",CultureInfo.InvariantCulture)
                +"  ["+source.Name()+"] "+message+Environment.NewLine;
            try
            {
                var file=new FileInfo(FileName);
                if(!file.Exists)Directory.CreateDirectory(folder);
                else if(file.Length+Encoding.UTF8.GetByteCount(line)>Limit)
                {
                    var previous=Path.Combine(folder,"activity.previous.log");
                    if(File.Exists(previous))File.Replace(FileName,previous,null);
                    else File.Move(FileName,previous);
                }
                File.AppendAllText(FileName,line,Encoding.UTF8);
            }
            catch(Exception e) when(StorageFailure(e)) { /* Monitoring must continue even if the log is locked. */ }
        }
        internal void Shown(Mode source,Notice notice)
        {
            // Previews have no threads. A restored popup is still the same notice.
            if(notice.Threads.Length==0 || notice.Logged)return;
            notice.Logged=true;
            int n=(int)notice.Round;
            string stage=notice.Round==Round.Timer?T("타이머 종료","Timer ended"):
                notice.Round==Round.Snooze?T("다시 알림 "+notice.Snoozes+"회차","Snoozed alert "+notice.Snoozes+"/2"):
                T((n+1)+"차 알림","Alert "+(n+1))+" ("+MinutesText(Labels.Alerts[n])+")";
            Write(source,stage+T(" 표시"," shown"));
        }
    }
}
