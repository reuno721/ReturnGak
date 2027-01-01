using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ReturnBell
{
    internal static class Tests
    {
        static int cases;
        static readonly DateTime t=new DateTime(2027,1,1,0,0,0,DateTimeKind.Utc);
        static readonly Guid chat=Guid.NewGuid(), turn=Guid.NewGuid();
        static DateTime At(double sec) { return t.AddSeconds(sec); }
        static void Check(bool ok,string name)
        {
            if(!ok) throw new Exception("Failed: "+name);
            ++cases;
        }
        static Reminder One()
        {
            var r=new Reminder();
            r.Accept(new Signal(chat,turn,t,SignalKind.Complete),t);
            return r;
        }
        static void TestActivityLog()
        {
            var dir=Path.GetFullPath("build/log-"+Guid.NewGuid().ToString("N"));
            var log=new ActivityLog(dir);
            var backup=Path.Combine(dir,"activity.previous.log");
            try
            {
                var m=new Monitors(log);m.Select(Mode.Both);
                var reply=new Signal(chat,turn,t,SignalKind.Complete);
                m.Codex.Accept(reply,t);m.Codex.Accept(reply,t);m.Antigravity.Accept(reply,t);
                m.Tick(At(1),Mode.Codex);m.Tick(At(60),null);
                var popup=m.Antigravity.Visible;
                log.Shown(Mode.Antigravity,popup);log.Shown(Mode.Antigravity,popup);
                log.Shown(Mode.Codex,new Notice(Round.First,Array.Empty<Guid>(),t));
                var lines=File.ReadAllLines(log.FileName);
                Check(lines.Length==4 && lines[0].Contains("[코덱스] 작업 완료 감지") &&
                    lines[1].Contains("[안티그래비티] 작업 완료 감지"),"log only genuine completions");
                Check(lines[2].Contains("[코덱스] 예약 해제 · 앱 복귀 감지") &&
                    lines[3].Contains("[안티그래비티] 1차 알림 (1분) 표시"),"log independent focus and one popup");
                m.Antigravity.Snooze(At(61));m.Tick(At(181),null);
                log.Shown(Mode.Antigravity,m.Antigravity.Visible);m.Antigravity.Dismiss();
                m.Codex.Accept(new Signal(chat,Guid.NewGuid(),At(182),SignalKind.Complete),At(182));
                m.Codex.Accept(new Signal(chat,Guid.NewGuid(),At(183),SignalKind.Start),At(183));
                m.Antigravity.Accept(new Signal(chat,Guid.NewGuid(),At(184),SignalKind.Complete),At(184));
                m.Antigravity.Accept(new Signal(chat,Guid.NewGuid(),At(185),SignalKind.Cancel),At(185));
                m.Antigravity.Accept(new Signal(chat,Guid.NewGuid(),At(186),SignalKind.Complete),At(186));
                m.Select(Mode.Codex);
                var output=File.ReadAllText(log.FileName);
                Check(output.Contains("다시 알림 1회차 표시") && output.Contains("알림 창 닫기") &&
                    output.Contains("새 작업 시작") && output.Contains("작업 취소") &&
                    output.Contains("감지 모드 변경"),"log release reasons");
                Check(!output.Contains(chat.ToString()) && !output.Contains(turn.ToString()),"no conversation IDs");
                Lang.Apply("en");
                var english=new Monitors(log);
                english.Select(Mode.Both);
                english.Antigravity.Accept(reply,t);
                english.Tick(At(60),null);
                log.Shown(Mode.Antigravity,english.Antigravity.Visible);
                english.Tick(At(61),Mode.Antigravity);
                string tail=File.ReadAllText(log.FileName).Substring(output.Length);
                Check(tail.Contains("[Antigravity] Reply received") && tail.Contains("Alert 1 (1 min) shown") &&
                    tail.Contains("Back in the app") && !tail.Any(ch=>ch>='가' && ch<='힣'),"English log");
                Lang.Apply("ko");
                using(var locked=File.Open(log.FileName,FileMode.Open,FileAccess.Read,FileShare.None))
                    m.Codex.Accept(new Signal(chat,Guid.NewGuid(),At(190),SignalKind.Complete),At(190));
                Check(m.Codex.Count==1,"locked log does not block reminders");
                for(int i=0;i<2;i++)
                {
                    File.WriteAllText(log.FileName,new string('x',256*1024));
                    log.Write(Mode.Timer,"타이머 시작");
                }
                Check(File.Exists(backup) && File.ReadAllLines(log.FileName).Length==1 &&
                    Directory.GetFiles(dir).Length==2,"keep one previous log");
            }
            finally
            {
                File.Delete(log.FileName);File.Delete(backup);
                if(Directory.Exists(dir))Directory.Delete(dir);
            }
        }
        static void TestTime()
        {
            var q=One();
            q.Accept(new Signal(chat,turn,t,SignalKind.Complete),At(1));
            q.Tick(At(59),false);Check(q.Visible==null && q.Completed==1,"no duplicate");
            q.Tick(At(60),false);Check(q.Visible?.Round==Round.First,"first 60");
            q.Tick(At(70),false);Check(q.Visible==null,"timeout");
            q.Tick(At(180),false);Check(q.Visible?.Round==Round.Three,"three");
            q.Tick(At(190),false);q.Tick(At(300),false);Check(q.Visible?.Round==Round.Five,"five");
            q.Tick(At(600),false);Check(q.Visible?.Round==Round.Last,"last");
            q.Tick(At(1801),false);Check(q.Visible?.Round==Round.Last,"last remains");
            q=One();q.Tick(At(1),true);
            Check(q.Count==0 && q.Visible==null,"already foreground when the completion arrives");
            q.Tick(At(60),false);Check(q.Visible==null,"no alert after a brief visit");
            q=One();q.Tick(At(60),false);
            q.Snooze(At(66));q.Tick(At(180),false);Check(q.Visible==null,"suppress last");
            q.Tick(At(186),false);Check(q.Visible?.Round==Round.Snooze,"manual 120");
            q.Snooze(At(187));q.Tick(At(306),false);Check(q.Visible==null,"no automatic after snooze");
            q.Tick(At(307),false);Check(q.Visible?.Snoozes==2,"twice");
            q.Snooze(At(308));Check(q.Visible!=null,"no third snooze");
            q.Tick(At(310),true);Check(q.Count==0,"cancel final immediately");
            q=One();q.Tick(At(60),false);q.Snooze(At(60));q.Tick(At(64),true);q.Tick(At(67),true);q.Tick(At(180),false);
            Check(q.Count==0 && q.Visible==null,"return cancels manual");
            q=One();q.Tick(At(60),false);q.Dismiss();q.Tick(At(200),false);
            Check(q.Visible==null && q.Count==0,"dismiss");
            q=One();q.Tick(At(60),false);
            var clicked=q.Visible;
            q.Accept(new Signal(Guid.NewGuid(),Guid.NewGuid(),At(61),SignalKind.Complete),At(61));
            q.Returned(clicked);
            Check(q.Visible==null && q.Count==1,"return button clears only displayed replies immediately");
            q.Tick(At(121),false);q.Returned(clicked);
            Check(q.Visible!=null && q.Count==1,"stale return cannot clear a different alert");
            q.Returned(q.Visible);q.Tick(At(700),false);
            Check(q.Visible==null && q.Count==0,"no repeats after a successful return");
            q=One();q.Accept(new Signal(chat,Guid.NewGuid(),At(45),SignalKind.Start),At(45));
            q.Tick(At(61),false);Check(q.Count==0,"next turn");
            q=One();q.Accept(new Signal(chat,turn,At(3),SignalKind.Abort),At(3));
            Check(q.Count==0,"interrupt");
            q=One();q.Suspend();q.Tick(At(181),false);Check(q.Visible==null,"lock");
            q.Resume(At(240));q.Tick(At(244),false);Check(q.Visible==null,"resume grace");
            q.Tick(At(245),false);Check(q.Visible?.Round==Round.Three,"one on wake");
            q=One();q.Accept(new Signal(Guid.NewGuid(),Guid.NewGuid(),t,SignalKind.Complete),t);
            q.Tick(At(60),false);Check(q.Visible.Threads.Length==2,"group");
            q.Pause(At(61),true);q.Accept(new Signal(chat,Guid.NewGuid(),At(120),SignalKind.Complete),At(120));
            q.Tick(At(1862),false);Check(!q.Paused(At(1862)) && q.Count==0,"pause discards");
            q.Reset();q.StartTimer(t,5);
            q.Tick(At(299),false);Check(q.Visible==null,"no early timer");
            q.Tick(At(300),false);Check(q.Visible?.Round==Round.Timer,"timer end without extra minute");
            q.Snooze(At(300));q.Tick(At(420),false);Check(q.Visible?.Snoozes==1,"timer snooze");
            q.Clear();q.Tick(At(999),false);Check(q.Count==0 && !q.Deadline.HasValue,"timer cancel");
            q.StartTimer(t,30);q.Suspend();q.Tick(At(1801),false);Check(q.Visible==null,"timer asleep");
            q.Resume(At(1801));q.Tick(At(1806),false);Check(q.Visible?.Round==Round.Timer,"timer after resume");
            var stop=new StopInput{Event="Stop",Chat=chat.ToString(),Root=chat.ToString(),Reason="NO_TOOL_CALL",Idle=true};
            Check(stop.Classify(out var id)==StopCode.Answer && id==chat,"AG complete");
            stop.Idle=false;Check(stop.Classify(out _)==StopCode.Busy,"AG active");
            stop.Idle=true;stop.Root=turn.ToString();Check(stop.Classify(out _)==StopCode.Child,"AG child");
            stop.Root=stop.Chat;stop.Reason="USER_CANCELED";Check(stop.Classify(out _)==StopCode.Cancel,"AG cancel");
            stop.Reason="ERROR";Check(stop.Classify(out _)==StopCode.Error,"AG error");
            stop.Reason="MAX_INVOCATIONS";Check(stop.Classify(out _)==StopCode.Other,"AG limit");
            var temp=Path.GetFullPath("build/check-"+Guid.NewGuid()+".json");
            File.WriteAllText(temp,"{\"other\":{\"enabled\":true}}");
            AgHooks.Set(true,temp);AgHooks.Set(true,temp);AgHooks.Set(false,temp);
            Check(File.ReadAllText(temp)=="{\"other\":{\"enabled\":true}}","preserve other hooks");File.Delete(temp);
        }
        static Monitors Both()
        {
            var pair=new Monitors();
            pair.Select(Mode.Both);
            var done=new Signal(chat,turn,t,SignalKind.Complete);
            pair.Codex.Accept(done,t);pair.Antigravity.Accept(done,t);
            return pair;
        }
        static void TestBoth()
        {
            var returned=Both();
            returned.Tick(At(60),null);
            returned.Codex.Returned(returned.Codex.Visible);
            Check(returned.Codex.Count==0 && returned.Antigravity.Visible!=null,
                "Codex button immediately clears Codex only");
            // Even identical IDs from independent providers must not merge.
            var m=Both();
            Check(m.Count==2,"independent provider IDs");
            m.Tick(At(60),null);
            Check(m.Codex.Visible?.Round==Round.First && m.Antigravity.Visible?.Round==Round.First,"two first notices");
            m.Codex.Snooze(At(61));
            Check(m.Codex.Visible==null && m.Antigravity.Visible!=null,"snooze one");
            m.Tick(At(180),null);m.Tick(At(181),null);
            Check(m.Codex.Visible?.Snoozes==1 && m.Antigravity.Visible?.Round==Round.Three,"independent rounds");
            m.Antigravity.Dismiss();
            Check(m.Count==1 && m.Codex.Visible!=null,"dismiss one");
            foreach(var source in new[]{Mode.Codex,Mode.Antigravity})
            {
                m=Both();m.Tick(At(59),source);m.Tick(At(62),source);
                Check(m.Count==1 && (source==Mode.Codex?m.Antigravity:m.Codex).Visible!=null,"focus only "+source);
                m=Both();m.Select(source);m.Select(Mode.Both);m.Tick(At(60),null);
                Check(m.Count==1 && (source==Mode.Codex?m.Codex:m.Antigravity).Visible!=null,"keep active "+source);
            }
            m=Both();m.ForegroundChanged(Mode.Codex,At(1));m.ForegroundChanged(null,At(1.08));
            Check(m.Codex.Count==0 && m.Antigravity.Count==1,"80ms visit followed by external link clears Codex only");
            m.Tick(At(60),null);
            Check(m.Codex.Visible==null && m.Antigravity.Visible!=null,"no repeat for the visited app");
            m.ForegroundChanged(Mode.Antigravity,At(61));
            Check(!m.Showing && m.Count==0,"window activation dismisses an on-screen notice immediately");
            m=Both();
            m.Pause(t,true);m.Select(Mode.Codex);m.Select(Mode.Both);
            Check(m.Count==0 && m.Codex.Paused(At(100)) && m.Antigravity.Paused(At(100)),"shared break");
            m=Both();m.Select(Mode.Timer);m.Timer.StartTimer(t,5);m.Tick(At(300),null);
            Check(m.Count==1 && m.Timer.Visible?.Round==Round.Timer,"exclusive timer");
            m.Select(Mode.Both);
            Check(!m.Showing && m.Count==0,"back to both");
        }
        static void TestQuickReturn()
        {
            var m=new Monitors();
            m.Select(Mode.Both);
            m.ForegroundChanged(Mode.Codex,At(1));
            m.ForegroundChanged(null,At(1.09));
            m.Codex.Accept(new Signal(chat,turn,At(1.04),SignalKind.Complete),At(1.5));
            Check(m.Codex.Count==0,"completion while active, link opened before next poll");
            m.Codex.Accept(new Signal(chat,Guid.NewGuid(),At(1.2),SignalKind.Complete),At(1.5));
            Check(m.Codex.Count==1,"reply after leaving still scheduled");
            m.Codex.Accept(new Signal(Guid.NewGuid(),Guid.NewGuid(),At(3),SignalKind.Complete),At(3));
            m.ForegroundChanged(Mode.Codex,At(2));
            m.ForegroundChanged(null,At(2.1));
            Check(m.Codex.Count==1,"delayed focus event cannot clear a newer reply");
            m.Tick(At(63),null);
            Check(m.Codex.Visible!=null,"reply outside app can still trigger an alert");
            m.Codex.Snooze(At(64));
            m.ForegroundChanged(Mode.Codex,At(65));
            Check(m.Codex.Count==0 && !m.Codex.ManualDue.HasValue,"snoozed alert clears on activation");
            m.Select(Mode.Timer);m.Timer.StartTimer(At(70),5);
            m.ForegroundChanged(Mode.Codex,At(71));
            Check(m.Timer.Deadline.HasValue,"AI window changes leave standalone timer running");
        }
        static void TestBothInputs(ConcurrentQueue<Signal> live)
        {
            var m=new Monitors();
            m.Select(Mode.Both);
            var key=Desktop.InstanceKey+".Test."+Guid.NewGuid().ToString("N");
            using(var bridge=new AgBridge(key))
            {
                var json="{\"hookEventName\":\"Stop\",\"conversationId\":\""+chat+
                    "\",\"fullyIdle\":true,\"terminationReason\":\"NO_TOOL_CALL\"}";
                using(var input=new MemoryStream(Encoding.UTF8.GetBytes(json)))
                    AgBridge.Receive(key,input);
                var now=DateTime.UtcNow;
                m.Collect(now,live,bridge);m.Collect(now,live,bridge);
                Check(m.Codex.Completed==1 && m.Antigravity.Completed==1 && m.Count==2,"one completion per input");
                m.Tick(now.AddMinutes(1),null);
                Check(m.Codex.Visible!=null && m.Antigravity.Visible!=null,"both input paths to UI");
            }
        }
        const string meta="{\"type\":\"session_meta\",\"payload\":{\"id\":\"";
        static string Header(string origin="Codex Desktop")
        {return meta+chat+"\",\"originator\":\""+origin+"\",\"thread_source\":\"user\"}}\n";}
        static string Data(Guid root,Guid id,DateTime when,string kind="task_complete")
        {
            return "{\"timestamp\":\""+when.ToString("O")+"\",\"ordinal\":123,\"type\":\"event_msg\",\"payload\":{\"type\":\""+
                kind+"\",\"root_turn_id\":\""+root+"\",\"turn_id\":\""+id+"\",\"last_agent_message\":\"fixture\"}}\n";
        }
        static void TestReader()
        {
            string dir=Path.GetFullPath("build/test-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            string file=Path.Combine(dir,"rollout-sample.jsonl");
            var utf=new UTF8Encoding(false);
            File.WriteAllText(file,Header()+Data(turn,turn,DateTime.UtcNow.AddDays(-1)),utf);
            var buffer=new byte[37];var c=new SessionCursor();var list=new List<Signal>();
            DateTime since=DateTime.UtcNow.AddSeconds(-1);
            c.Read(file,since,buffer,list.Add);Check(list.Count==0,"skip old");
            string s=Data(turn,turn,DateTime.UtcNow);
            File.AppendAllText(file,Data(Guid.NewGuid(),turn,DateTime.UtcNow)+s.Substring(0,100),utf);
            c.Read(file,since,buffer,list.Add);Check(list.Count==0,"partial and subagent ignored");
            File.AppendAllText(file,s.Substring(100),utf);
            c.Read(file,since,buffer,list.Add);c.Read(file,since,buffer,list.Add);
            Check(list.Count==1 && list[0].Turn==turn,"finish partial once");
            File.WriteAllText(file,Header("other")+s,utf);
            new SessionCursor().Read(file,since,buffer,list.Add);
            Check(list.Count==1,"other client");
            string created=Header().Replace("\"user\"","\"agent_created_thread\"");
            var parent=Guid.NewGuid();
            File.WriteAllText(file,created+Data(parent,turn,DateTime.UtcNow,"task_started")+
                Data(parent,turn,DateTime.UtcNow),utf);
            var sidebar=new List<Signal>();
            new SessionCursor().Read(file,since,buffer,sidebar.Add);
            Check(sidebar.Count==2 && sidebar[0].Kind==SignalKind.Start && sidebar[1].Kind==SignalKind.Complete &&
                sidebar.All(x=>x.Turn==turn && x.Thread==chat),"desktop created chat with different root");
            foreach(var ignored in new[]{created.Replace("agent_created_thread","subagent"),
                created.Replace("agent_created_thread","automation"),created.Replace("Codex Desktop","other"),
                created.Replace("\"payload\":{","\"payload\":{\"source\":{\"subagent\":{}},")})
            {
                File.WriteAllText(file,ignored+Data(turn,turn,DateTime.UtcNow),utf);
                new SessionCursor().Read(file,since,buffer,sidebar.Add);
                Check(sidebar.Count==2,"no hidden or foreign signals");
            }
            File.WriteAllText(file,Header()+Data(turn,turn,DateTime.UtcNow.AddHours(-2)),utf);
            var live=new ConcurrentQueue<Signal>();
            using(var feed=new SessionFeed(dir,live.Enqueue))
            {
                Check(SpinWait.SpinUntil(()=>feed.Watching,3000),"live watcher ready");
                string next=Path.Combine(dir,"new-day");
                Directory.CreateDirectory(next);
                string f=Path.Combine(next,"rollout-test.jsonl");
                File.WriteAllText(f,Header()+Data(turn,turn,DateTime.UtcNow,"task_started"),utf);
                Check(SpinWait.SpinUntil(()=>live.Count>=1,4000),"new file");
                var start=DateTime.UtcNow;
                File.AppendAllText(f,Data(turn,turn,start),utf);
                Check(SpinWait.SpinUntil(()=>live.Count>=2,4000),"live update");
                Console.WriteLine("Local fixture file change to event: {0:0} ms",(DateTime.UtcNow-start).TotalMilliseconds);
                feed.Recover();Thread.Sleep(220);
                Check(live.Count==2 && live.First().Kind==SignalKind.Start && live.Last().Kind==SignalKind.Complete,"no replay");
                TestBothInputs(live);
                File.Delete(f);
                Directory.Delete(next);
            }
            File.Delete(file);
            Directory.Delete(dir);
        }
        static void Preview(Window w,string name)
        {
            var panel=(FrameworkElement)w.Content;
            panel.Measure(new Size(w.Width,double.PositiveInfinity));
            panel.Arrange(new Rect(0,0,w.Width,panel.DesiredSize.Height));
            panel.UpdateLayout();
            var b=new RenderTargetBitmap((int)w.Width,(int)Math.Ceiling(panel.ActualHeight),96,96,PixelFormats.Pbgra32);
            b.Render(panel);
            var png=new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(b));
            using(var f=File.Create("build/"+name+".png")) png.Save(f);
            Check(panel.ActualHeight>130 && panel.ActualHeight<510,"layout "+name);
            if(Lang.English)Check(!HasKorean(panel),"English UI "+name);
        }
        static bool HasKorean(DependencyObject view)
        {
            if(view is System.Windows.Controls.TextBlock text && text.Text.Any(ch=>ch>='가' && ch<='힣'))return true;
            for(int i=0;i<VisualTreeHelper.GetChildrenCount(view);i++)
                if(HasKorean(VisualTreeHelper.GetChild(view,i)))return true;
            return false;
        }
        static void TestStack()
        {
            Action noop=()=>{};
            // Exercise real WPF layout without displaying notifications to the desktop user.
            var first=new Nudge(new Notice(Round.First,new[]{chat},t),Mode.Codex,10,noop,noop,noop){Opacity=0};
            var later=new Nudge(new Notice(Round.Three,new[]{chat},t),Mode.Antigravity,10,noop,noop,noop){Opacity=0};
            try
            {
                first.Show();later.Show();
                first.UpdateLayout();later.UpdateLayout();
                first.StackAbove(null);later.StackAbove(first);
                Rect Bounds(Window w)=>new Rect(w.Left,w.Top,w.ActualWidth,w.ActualHeight);
                var a=Bounds(first);var b=Bounds(later);
                Console.WriteLine("Dual layout: first {0}, second {1}, overlap={2}, vertical gap={3:0.0} DIP",a,b,a.IntersectsWith(b),a.Top-b.Bottom);
                Check(a.Height>100 && b.Height>100 && !a.IntersectsWith(b),"separate notification windows");
                Check(SystemParameters.WorkArea.Contains(a) && SystemParameters.WorkArea.Contains(b),"inside work area");
                later.StackAbove(null);
                Check(Math.Abs(Bounds(later).Bottom-a.Bottom)<1,"move down after first closes");
            }
            finally {later.Close();first.Close();}
        }
        static void TestLanguages()
        {
            var oldUi=CultureInfo.CurrentUICulture;
            var oldFormat=CultureInfo.CurrentCulture;
            try
            {
                foreach(var locale in new[]{"ko-KR","en-US","ja-JP","fr-FR"})
                {
                    bool korean=locale=="ko-KR";
                    CultureInfo.CurrentUICulture=CultureInfo.GetCultureInfo(locale);
                    CultureInfo.CurrentCulture=CultureInfo.GetCultureInfo(korean?"en-US":"ko-KR");
                    foreach(string pref in new[]{null,"","auto","invalid","ko","en"})
                    {
                        Lang.Apply(pref);
                        bool useKorean=pref=="ko" || (pref!="en" && korean);
                        Check(Lang.AppName==(useKorean?"복귀각":"ReturnGak") && Mode.Both.Name()==(useKorean?"둘 다":"Both"),
                            locale+" with "+pref);
                    }
                }
            }
            finally {CultureInfo.CurrentUICulture=oldUi;CultureInfo.CurrentCulture=oldFormat;}
            var active=Both();
            var timer=new Reminder(Mode.Timer);
            timer.StartTimer(t,10);
            Lang.Apply("en");
            active.Tick(At(60),null);
            Check(active.Codex.Next(At(60))=="Alert on screen" && active.Count==2,"English pending alerts");
            Lang.Apply("ko");
            Check(timer.Deadline==At(600) && active.Count==2 && active.Codex.Next(At(61)).Contains("알림"),"language keeps deadlines");
        }
        static void TestUi(string code)
        {
            Lang.Apply(code);
            string prefix=Lang.English?"EN-":"";
            Action noop=()=>{};
            var panel=new Dashboard(x=>{},x=>{},noop,noop,noop,noop);
            var check=new Monitors();double height=0;
            foreach(var mode in new[]{Mode.Codex,Mode.Antigravity,Mode.Both,Mode.Timer,Mode.Timer})
            {
                check.Select(mode);
                var state=mode.ToString();
                if(mode==Mode.Timer && height<0){check.Timer.StartTimer(t,10);state="Counting";}
                panel.Refresh(check,t,Mode.Both,10,true,true,false,false);
                Preview(panel,prefix+state);
                var h=((FrameworkElement)panel.Content).ActualHeight;
                if(height!=0)Check(h==Math.Abs(height),"equal height: "+state);
                height=mode==Mode.Timer?-h:h;
            }
            var pair=Both();
            panel.Refresh(pair,At(7),Mode.Both,10,true,true,false,false);
            Preview(panel,prefix+"BothWaiting");
            Check(((FrameworkElement)panel.Content).ActualHeight==Math.Abs(height),"equal height with two pending");
            panel.Refresh(pair,At(7),Mode.Both,10,true,false,false,true);
            Preview(panel,"BothPartial");
            Check(((FrameworkElement)panel.Content).ActualHeight==Math.Abs(height),"equal height with one provider");
            Console.WriteLine("Dashboard height "+Math.Abs(height));
            foreach(var round in new[]{Round.First,Round.Three,Round.Five,Round.Last,Round.Snooze,Round.Timer})
                Preview(new Nudge(new Notice(round,new[]{chat},t,round==Round.Snooze?2:0),Mode.Antigravity,10,noop,noop,noop),prefix+"Notice-"+round.ToString());
            if(Lang.English)
            {
                Preview(new Nudge(new Notice(Round.First,Array.Empty<Guid>(),t),Mode.Antigravity,10,noop,noop,noop,x=>{}),prefix+"Preview");
                pair.Pause(t,true);
                panel.Refresh(pair,At(1),Mode.Both,10,true,true,false,false);
                Preview(panel,prefix+"Paused");
                Check(((FrameworkElement)panel.Content).ActualHeight==Math.Abs(height),"equal height while paused");
            }
            TestStack();
        }
        [STAThread] static int Main()
        {
            try
            {
                TestLanguages();
                Lang.Apply("ko");
                TestTime();TestBoth();TestQuickReturn();TestReader();TestActivityLog();
                var app=new Application {ShutdownMode=ShutdownMode.OnExplicitShutdown};
                TestUi("ko");
                TestUi("en");
                Lang.Apply("auto");
                Console.WriteLine("Desktop windows Codex="+(Desktop.Target()!=IntPtr.Zero)+", AG="+(Desktop.Target(Mode.Antigravity)!=IntPtr.Zero));
                Console.WriteLine("Passed {0} checks",cases);
                app.Shutdown();
                return 0;
            }
            catch(Exception e){Console.Error.WriteLine(e);return 1;}
        }
    }
}
