using System;
using System.Collections.Generic;
using System.Collections.Concurrent;
using System.Linq;

using static ReturnBell.Lang;

namespace ReturnBell
{
    internal enum Mode { Codex, Antigravity, Both, Timer }
    internal enum Round { First, Three, Five, Last, Snooze, Timer }
    internal static class Labels
    {
        internal static string Name(this Mode mode)=>mode==Mode.Codex?T("코덱스","Codex"):mode==Mode.Antigravity?T("안티그래비티","Antigravity"):mode==Mode.Both?T("둘 다","Both"):T("기타 업무","Timer");
        internal static bool Includes(this Mode mode,Mode source)=>mode==source ||
            (mode==Mode.Both && (source==Mode.Codex || source==Mode.Antigravity));
        internal static readonly int[] Minutes={5,10,15,30};
        internal static readonly int[] Alerts={1,3,5,10};
    }
    // Each source owns its thread IDs, focus duration, snoozes and pending notifications.
    internal sealed class Monitors
    {
        internal readonly Reminder Codex,Antigravity,Timer;
        internal Monitors(ActivityLog log=null)
        {
            Codex=new Reminder(Mode.Codex,log);
            Antigravity=new Reminder(Mode.Antigravity,log);
            Timer=new Reminder(Mode.Timer,log);
        }
        internal Mode Selected {get;private set;}
        Mode? active;
        internal Reminder Primary=>Selected==Mode.Timer?Timer:Selected==Mode.Antigravity?Antigravity:Codex;
        internal int Count=>Codex.Count+Antigravity.Count+Timer.Count;
        internal bool Showing=>Codex.Visible!=null || Antigravity.Visible!=null || Timer.Visible!=null;
        internal void Select(Mode next)
        {
            active=null;
            // A break applies to both AIs even when the selection changes.
            if(next==Mode.Timer){Codex.Reset();Antigravity.Reset();}
            else
            {
                if(!next.Includes(Mode.Codex))Codex.Reset(true);
                if(!next.Includes(Mode.Antigravity))Antigravity.Reset(true);
            }
            if(next!=Mode.Timer)Timer.Reset();
            Selected=next;
        }
        internal void Pause(DateTime now,bool value)
        {
            Codex.Pause(now,value);
            Antigravity.Pause(now,value);
        }
        internal void Collect(DateTime now,ConcurrentQueue<Signal> events,AgBridge bridge)
        {
            if(Selected.Includes(Mode.Codex) && events!=null)
                while(events.TryDequeue(out var ev))Codex.Accept(ev,now);
            if(Selected.Includes(Mode.Antigravity) && bridge!=null)
            {
                bridge.Drain(ev=>Antigravity.Accept(ev,now));
                bridge.SchedulerCount(Antigravity.Completed);
            }
        }
        // When a link opens in another app, the source was active until this switch.
        // This also covers completions still in the file watcher or hook queue.
        internal void ForegroundChanged(Mode? front,DateTime when)
        {
            if(Selected.Includes(Mode.Codex) && (front==Mode.Codex || active==Mode.Codex))
                Codex.Focused(when);
            if(Selected.Includes(Mode.Antigravity) && (front==Mode.Antigravity || active==Mode.Antigravity))
                Antigravity.Focused(when);
            active=front;
        }
        internal void Tick(DateTime now,Mode? front)
        {
            if(Selected.Includes(Mode.Codex))Codex.Tick(now,front==Mode.Codex);
            if(Selected.Includes(Mode.Antigravity))Antigravity.Tick(now,front==Mode.Antigravity);
            if(Selected==Mode.Timer)Timer.Tick(now,false);
        }
        internal void Suspend(){active=null;Codex.Suspend();Antigravity.Suspend();Timer.Suspend();}
        internal void Resume(DateTime now){active=null;Codex.Resume(now);Antigravity.Resume(now);Timer.Resume(now);}
    }

    internal sealed class Notice
    {
        internal readonly Round Round;
        internal readonly Guid[] Threads;
        internal readonly DateTime HideAt;
        internal readonly int Snoozes;
        internal bool Logged;
        internal Notice(Round round,Guid[] threads,DateTime now,int snoozes=0,DateTime? until=null)
        {
            Round=round;Threads=threads;Snoozes=snoozes;
            HideAt=until??(round==Round.Last || round==Round.Timer || round==Round.Snooze?DateTime.MaxValue:now.AddSeconds(10));
        }
    }

    internal sealed class Reminder
    {
        readonly Mode source;
        readonly ActivityLog log;
        internal Reminder(Mode source=Mode.Codex,ActivityLog log=null)
        {this.source=source;this.log=log;}
        void Record(string message)=>log?.Write(source,message);
        void Released(string reason,int count=1)
        {
            Record(T("예약 해제 · ","Cleared · ")+reason+(count>1?" ("+ReplyCount(count)+")":""));
        }
        sealed class Job
        {
            internal Guid Turn;
            internal DateTime When;
            internal DateTime? Manual;
            internal int Delivered,Snoozes;
        }
        readonly Dictionary<Guid,Job> waiting=new Dictionary<Guid,Job>();
        readonly HashSet<Guid> seen=new HashSet<Guid>();
        readonly Queue<Guid> history=new Queue<Guid>();
        readonly Dictionary<Guid,DateTime> latest=new Dictionary<Guid,DateTime>();
        DateTime lastActive;
        static string FocusReason=>T("앱 복귀 감지 (창 활성화)","Back in the app (window activated)");
        DateTime quietUntil;
        bool suspended;
        internal DateTime PausedUntil { get; private set; }
        internal int Completed { get; private set; }
        internal Notice Visible { get; private set; }
        internal int Count=>waiting.Count;
        internal bool Paused(DateTime now)=>PausedUntil>now;
        internal DateTime? Deadline {get;private set;}
        internal void StartTimer(DateTime now,int minutes)
        {
            if(!Labels.Minutes.Contains(minutes))throw new ArgumentOutOfRangeException(nameof(minutes));
            Pause(now,false);Clear(T("타이머 재시작","Timer restarted"));
            Deadline=now.AddMinutes(minutes);
            Record(T("타이머 시작 · ","Timer started · ")+MinutesText(minutes));
        }
        internal void Pause(DateTime now,bool value)
        {
            PausedUntil=value?now.AddMinutes(30):DateTime.MinValue;
            if(value) Clear(BreakLabel);
        }
        internal void Clear(string reason=null)
        {
            if(Count>0 || Deadline.HasValue)Released(reason??T("직접 취소","Cancelled manually"),Count);
            waiting.Clear();Visible=null;Deadline=null;
        }
        internal void Reset(bool keepPause=false)
        {Clear(T("감지 모드 변경","Mode changed"));lastActive=DateTime.MinValue;if(!keepPause)PausedUntil=DateTime.MinValue;Completed=0;}

        void Remove(Guid key,string reason)
        {
            if(waiting.Remove(key))Released(reason);
            if(Visible!=null && Visible.Threads.Contains(key))
            {
                var remain=Visible.Threads.Where(t=>t!=key).ToArray();
                Visible=remain.Length==0?null:new Notice(Visible.Round,remain,default,Visible.Snoozes,Visible.HideAt){Logged=Visible.Logged};
            }
        }
        internal void Accept(Signal signal,DateTime now)
        {
            if(signal.Utc>now.AddSeconds(5) || signal.Utc<now.AddMinutes(-30))return;
            if(latest.TryGetValue(signal.Thread,out var stamp) && stamp>signal.Utc)return;
            if(signal.Kind==SignalKind.Complete && seen.Contains(signal.Turn))return;
            latest[signal.Thread]=signal.Utc;
            if(latest.Count>512)latest.Remove(latest.OrderBy(p=>p.Value).First().Key);
            if(signal.Kind!=SignalKind.Complete)
            {
                // Codex aborts refer to a specific turn. Antigravity reports cancellation per conversation.
                if(waiting.TryGetValue(signal.Thread,out var older) &&
                    (signal.Kind!=SignalKind.Abort || older.Turn==signal.Turn))
                    Remove(signal.Thread,signal.Kind==SignalKind.Start?T("같은 대화에서 새 작업 시작","New task in the same chat"):
                        signal.Kind==SignalKind.Error?T("작업 오류","Task error"):signal.Kind==SignalKind.Cancel?T("작업 취소","Task cancelled"):T("작업 중단","Task interrupted"));
                return;
            }
            seen.Add(signal.Turn);history.Enqueue(signal.Turn);
            if(history.Count>2048)seen.Remove(history.Dequeue());
            Completed++;
            if(Paused(now) || signal.Utc<PausedUntil)
            {Record(T("작업 완료 감지 · 쉬는 중이라 알림 생략","Reply received · Alerts paused"));return;}
            Remove(signal.Thread,T("같은 대화의 새 답변으로 교체","New reply in the same chat"));
            Record(T("작업 완료 감지","Reply received"));
            if(signal.Utc<=lastActive){Released(FocusReason);return;}
            waiting[signal.Thread]=new Job{Turn=signal.Turn,When=signal.Utc};
        }
        internal void Dismiss()=>ReleaseNotice(Visible,T("알림 창 닫기","Alert dismissed"));
        internal void Returned(Notice clicked)=>ReleaseNotice(clicked,T("복귀 버튼 · 앱 전환 확인","Return button · App activated"));
        void ReleaseNotice(Notice notice,string reason)
        {
            // A delayed activation must never acknowledge a newer alert.
            if(notice==null || notice!=Visible)return;
            Released(reason,notice.Threads.Distinct().Count());
            foreach(var key in notice.Threads)waiting.Remove(key);
            Visible=null;
        }
        internal void Snooze(DateTime now)
        {
            if(Visible==null || Visible.Snoozes>=2)return;
            Record(T("2분 뒤 다시 알림 예약 · "+(Visible.Snoozes+1)+"회차","Snoozed for 2 min · "+(Visible.Snoozes+1)+"/2"));
            foreach(var key in Visible.Threads)
            {
                var job=waiting[key];
                job.Delivered=Labels.Alerts.Length;
                job.Snoozes++;
                job.Manual=now.AddMinutes(2);
            }
            Visible=null;
        }
        internal DateTime? ManualDue=>waiting.Values.Select(j=>j.Manual).Min();
        internal void Suspend(){suspended=true;}
        internal void Resume(DateTime now)
        {suspended=false;quietUntil=now.AddSeconds(5);}
        internal bool Quiet(DateTime now)=>suspended||now<quietUntil;
        internal void Focused(DateTime when)
        {
            if(source==Mode.Timer || suspended || when<lastActive)return;
            lastActive=when;
            if(Count==0)return;
            // An older foreground event must not clear a later reply.
            if(waiting.Values.All(j=>j.When<=when)){Clear(FocusReason);return;}
            foreach(var key in waiting.Where(p=>p.Value.When<=when).Select(p=>p.Key).ToArray())
                Remove(key,FocusReason);
        }
        internal void Tick(DateTime now,bool focused)
        {
            if(Visible!=null && now>=Visible.HideAt)Visible=null;
            if(suspended || Paused(now))return;
            if(Deadline.HasValue && now>=Deadline.Value && !Quiet(now))
            {
                Deadline=null;
                waiting[Guid.Empty]=new Job{When=now,Delivered=4};
                Visible=new Notice(Round.Timer,new[]{Guid.Empty},now);
            }
            if(focused){Focused(now);return;}
            if(Count==0)return;
            if(Quiet(now))return;
            var due=new List<Guid>();
            Round round=Round.First;
            foreach(var p in waiting)
            {
                Job j=p.Value;
                if(j.Manual.HasValue)
                {
                    if(now<j.Manual.Value)continue;
                    j.Manual=null;
                    round=Round.Snooze;
                }
                else
                {
                    int step=Array.FindLastIndex(Labels.Alerts,m=>now>=j.When.AddMinutes(m));
                    if(step<j.Delivered)continue;
                    j.Delivered=step+1;
                    if(step>(int)round)round=(Round)step;
                }
                due.Add(p.Key);
            }
            if(due.Count==0)return;
            if(Visible!=null)
            {
                due.AddRange(Visible.Threads);
                if(Visible.Round>round)round=Visible.Round;
            }
            Visible=new Notice(round,due.ToArray(),now,due.Max(id=>waiting[id].Snoozes));
        }
        internal string Next(DateTime now)
        {
            if(Paused(now))return T("","Resuming at ")+PausedUntil.ToLocalTime().ToString("HH:mm")+T("에 다시 켜져요.","");
            if(Count==0)return T("답변 후 1분 안에 돌아오시면 조용히 있을게요.","No alerts if you return within a minute.");
            if(Visible!=null)return T("알림을 표시하고 있어요.","Alert on screen");
            var due=waiting.Values.Select(j=>j.Manual??(j.Delivered<4?j.When.AddMinutes(Labels.Alerts[j.Delivered]):DateTime.MaxValue)).Min();
            if(due==DateTime.MaxValue)return T("복귀를 기다리고 있어요.","Waiting for you to return");
            return T("다음 알림까지 ","Next alert in ")+Math.Max(0,(int)Math.Ceiling((due-now).TotalSeconds))+T("초","s");
        }
    }
}
