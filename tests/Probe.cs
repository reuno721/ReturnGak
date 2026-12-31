using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Text;
using ReturnBell;

internal static class Probe
{
    static readonly string result=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"실시간_수신_결과.txt");
    static void Report(string status)
    {
        File.WriteAllText(result,"복귀각 · 코덱스 PC 앱 실시간 수신 점검\r\n\r\n"+status+
            "\r\n\r\n이 점검은 시작할 때 진행 중이던 응답 한 건만 확인합니다. 대화 내용은 저장하지 않습니다.\r\n",
            new UTF8Encoding(true));
    }
    static int Audit(Signal target,string path)
    {
        var signals=new ConcurrentQueue<Signal>();
        var elapsed=System.Diagnostics.Stopwatch.StartNew();
        string waiting="대기 중  ·  이번 답변이 끝나면 수신 여부가 표시됩니다.";
        bool changed=false;
        using(var feed=new SessionFeed(SessionFeed.DefaultRoot,signals.Enqueue))
        using(var watcher=new FileSystemWatcher(Path.GetDirectoryName(path),Path.GetFileName(path)))
        {
            watcher.NotifyFilter=NotifyFilters.Size|NotifyFilters.LastWrite;
            watcher.Changed+=(s,e)=>Volatile.Write(ref changed,true);
            watcher.EnableRaisingEvents=true;
            Report(waiting);
            bool transport=false;
            while(elapsed.Elapsed.TotalMinutes<15)
            {
                if(!transport && Volatile.Read(ref changed))
                {
                    transport=true;
                    Report(waiting+"\r\n현재 대화의 실시간 파일 변경을 감지했습니다.");
                }
                while(signals.TryDequeue(out var ev))
                {
                    if(ev.Thread!=target.Thread || ev.Turn!=target.Turn) continue;
                    if(ev.Kind==SignalKind.Abort){Report("응답이 중단되어 점검을 종료했습니다.");return 1;}
                    if(ev.Kind==SignalKind.Complete)
                    {
                        var now=DateTime.UtcNow;
                        Report("수신 성공  ·  이번 응답의 task_complete와 시작 신호가 일치합니다.\r\n"+
                            "완료 기록  "+ev.Utc.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss.fff")+
                            "\r\n수신 시각  "+now.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss.fff")+
                            "\r\n기록부터 감지까지 약 "+(now-ev.Utc).TotalMilliseconds.ToString("0")+" ms");
                        return 0;
                    }
                }
                Thread.Sleep(40);
            }
        }
        Report("15분 동안 해당 응답의 완료 신호를 확인하지 못해 점검을 종료했습니다.");
        return 1;
    }

    static int Main(string[] args)
    {
        bool audit=args.Length>0 && args[0]=="--audit";
        Guid id;
        if(!Guid.TryParse(args.Length==0||audit?Environment.GetEnvironmentVariable("CODEX_THREAD_ID"):args[0],out id))
            return 2;
        var f=new DirectoryInfo(SessionFeed.DefaultRoot).EnumerateFiles("rollout-*"+id+"*.jsonl",SearchOption.AllDirectories)
            .OrderByDescending(x=>x.LastWriteTimeUtc).FirstOrDefault();
        if(f==null) return 3;
        var list=new List<Signal>();
        var cursor=new SessionCursor();
        var buffer=new byte[65536];
        cursor.Read(f.FullName,DateTime.MinValue,buffer,list.Add,true);
        if(audit)
        {
            var last=list.LastOrDefault(s=>s.Thread==id);
            if(last==null || last.Kind!=SignalKind.Start)
            { Report("진행 중인 응답을 찾지 못했습니다.");return 4; }
            return Audit(last,f.FullName);
        }
        int before=list.Count;
        cursor.Read(f.FullName,DateTime.MinValue,buffer,list.Add,true);
        var starts=new HashSet<Guid>(list.Where(e=>e.Kind==SignalKind.Start).Select(e=>e.Turn));
        var completions=list.Where(e=>e.Kind==SignalKind.Complete).ToList();
        int matches=completions.Count(e=>starts.Contains(e.Turn));
        int duplicates=completions.Count-completions.Select(e=>e.Turn).Distinct().Count();
        Console.WriteLine("Codex Desktop starts={0}, completions={1}, matched={2}, duplicates={3}, reread={4}",
            starts.Count,completions.Count,matches,duplicates,list.Count-before);
        return matches>0 && matches==completions.Count && duplicates==0 && list.Count==before?0:1;
    }
}
