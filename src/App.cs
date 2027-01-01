using System.IO;
using System;
using System.Collections.Concurrent;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;
using Forms=System.Windows.Forms;
using static ReturnBell.Lang;

[assembly:System.Reflection.AssemblyTitle("복귀각")]
[assembly:System.Reflection.AssemblyProduct("복귀각")]
[assembly:System.Reflection.AssemblyVersion("1.3.2.0")]

namespace ReturnBell
{
    internal sealed class BellApp : Application
    {
        sealed class Channel
        {
            internal readonly Mode Source;
            internal readonly Reminder Queue;
            internal Nudge Popup;
            internal long Order;
            internal Notice Shown,Sample;
            internal bool Opening;
            internal Forms.ToolStripMenuItem OpenItem,ClearItem;
            internal Channel(Mode source,Reminder queue){Source=source;Queue=queue;}
        }
        readonly ActivityLog log=new ActivityLog();
        readonly Monitors monitors;
        readonly Channel[] channels;
        ConcurrentQueue<Signal> codexEvents;
        readonly DispatcherTimer timer=new DispatcherTimer {Interval=TimeSpan.FromMilliseconds(500)};
        readonly EventWaitHandle activate;
        Forms.NotifyIcon tray;
        Forms.ToolStripMenuItem pause;
        Icon idle,waiting;
        Dashboard panel;
        AgBridge bridge;
        ForegroundWatch foreground;
        Mode mode=>monitors.Selected;
        Mode prior;
        bool hookError;
        int minutes=10;
        readonly string options=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"ReturnBell","options.txt");
        SessionFeed feed;
        bool locked,sleeping,disposing;
        string statusText;
        DateTime clock;
        bool marked;
        long nextOrder;
        DateTime verifyUntil;

        [STAThread]
        static int Main(string[] args)
        {
            if(args.Contains("--ag-stop"))return AgBridge.Receive();
            using(var request=new EventWaitHandle(false,EventResetMode.AutoReset,Desktop.InstanceKey+".show"))
            using(var mutex=new Mutex(true,Desktop.InstanceKey,out var first))
            {
                bool quiet=args.Contains("--tray");
                if(!first){if(!quiet) request.Set();return 0;}
                try
                {
                    var app=new BellApp(request);
                    if(args.Contains("--verify-notices"))
                    {
                        app.verifyUntil=DateTime.UtcNow.AddMinutes(5);
                        app.TraceNotice("start");
                    }
                    app.Startup+=(s,e)=>app.Start(quiet,args.Contains("--test-ag"));
                    return app.Run();
                }
                finally {mutex.ReleaseMutex();}
            }
        }
        BellApp(EventWaitHandle signal)
        {
            ShutdownMode=ShutdownMode.OnExplicitShutdown;activate=signal;
            monitors=new Monitors(log);
            channels=new[]{new Channel(Mode.Codex,monitors.Codex),new Channel(Mode.Antigravity,monitors.Antigravity),
                           new Channel(Mode.Timer,monitors.Timer)};
        }

        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr handle);
        static Icon Mark(Icon normal)
        {
            using(var bitmap=new Bitmap(32,32))
            using(var g=Graphics.FromImage(bitmap))
            {
                g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                g.DrawIcon(normal,new Rectangle(0,0,32,32));
                g.FillEllipse(Brushes.MidnightBlue,17,0,15,15);g.FillEllipse(Brushes.Aquamarine,19,2,11,11);
                IntPtr h=bitmap.GetHicon();
                try {using(var tmp=Icon.FromHandle(h)) return (Icon)tmp.Clone();}
                finally {DestroyIcon(h);}
            }
        }
        void Start(bool quiet,bool test)
        {
            Mode initial=Mode.Codex;
            string language="auto";
            try
            {
                if(File.Exists(options))
                {
                    var values=File.ReadAllLines(options);
                    if(values.Length>2)language=values[2];
                    if(values.Length>0 && values[0]=="Antigravity")initial=Mode.Antigravity;
                    if(values.Length>0 && values[0]=="Both")initial=Mode.Both;
                    if(values.Length>1 && int.TryParse(values[1],out int value)&& Labels.Minutes.Contains(value))minutes=value;
                }
            }
            catch(IOException){}
            catch(UnauthorizedAccessException){}
            Lang.Apply(language);
            log.Ensure();
            idle=Icon.ExtractAssociatedIcon(Forms.Application.ExecutablePath)??SystemIcons.Information;
            waiting=Mark(idle);
            tray=new Forms.NotifyIcon{Icon=idle,ContextMenuStrip=CreateMenu(),Text=AppName,Visible=true};
            tray.MouseClick+=(s,e)=>{if(e.Button==Forms.MouseButtons.Left)ShowPanel();};
            SystemEvents.SessionSwitch+=OnSession;
            SystemEvents.PowerModeChanged+=OnPower;
            timer.Tick+=(s,e)=>Tick();
            clock=DateTime.UtcNow;
            Select(test?Mode.Antigravity:initial,false);
            timer.Start();
            if(!quiet) ShowPanel();
            Tick();
        }
        Forms.ContextMenuStrip CreateMenu()
        {
            var menu=new Forms.ContextMenuStrip();
            menu.Items.Add(OpenLabel(AppName),null,(s,e)=>ShowPanel());
            foreach(var c in channels)
            {
                if(c.Source==Mode.Timer)continue;
                c.OpenItem=new Forms.ToolStripMenuItem(OpenLabel(c.Source.Name()),null,(s,e)=>Open(c));
                menu.Items.Add(c.OpenItem);
            }
            menu.Items.Add(PreviewLabel,null,(s,e)=>Preview());
            pause=new Forms.ToolStripMenuItem(BreakLabel,null,(s,e)=>Toggle());menu.Items.Add(pause);
            foreach(var c in channels)
            {
                var label=c.Source==Mode.Timer?T("타이머 종료","End timer"):
                    T(c.Source.Name()+" 이번 알림 끄기","Clear "+c.Source.Name()+" alerts");
                c.ClearItem=new Forms.ToolStripMenuItem(label,null,(s,e)=>Clear(c));
                menu.Items.Add(c.ClearItem);
            }
            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add(T("로그 보기","View log"),null,(s,e)=>ShowLog());
            var languages=new Forms.ToolStripMenuItem("언어 / Language");
            foreach(string code in new[]{"auto","ko","en"})
            {
                string label=code=="auto"?T("Windows 표시 언어","Windows language"):code=="ko"?"한국어":"English";
                var item=new Forms.ToolStripMenuItem(label){Checked=Lang.Preference==code};
                item.Click+=(s,e)=>Dispatcher.BeginInvoke(new Action(()=>SwitchLanguage(code)));
                languages.DropDownItems.Add(item);
            }
            menu.Items.Add(languages);
            menu.Items.Add(T("복귀각 종료","Exit ReturnGak"),null,(s,e)=>Shutdown());
            return menu;
        }
        void SwitchLanguage(string code)
        {
            if(disposing || Lang.Preference==code)return;
            if(!Save(code))
            {
                MessageBox.Show(T("언어 설정을 저장할 수 없어요.","Could not save the language setting."),AppName);
                return;
            }
            Lang.Apply(code);
            // Recreate only views. All watchers, pending notifications and timers stay in place.
            var oldMenu=tray.ContextMenuStrip;
            tray.ContextMenuStrip=CreateMenu();
            oldMenu.Dispose();
            if(panel!=null)
            {
                bool visible=panel.IsVisible;
                double left=panel.Left,top=panel.Top;
                panel.ClosingApp=true;
                panel.Close();panel=null;
                if(visible)
                {
                    panel=NewPanel();
                    panel.WindowStartupLocation=WindowStartupLocation.Manual;
                    panel.Left=left;panel.Top=top;
                    ShowPanel();
                }
            }
            foreach(var c in channels)
            {
                c.Popup?.Close();c.Popup=null;c.Shown=null;
            }
            Update();
        }
        void ShowLog()
        {
            try
            {
                if(!log.Ensure())throw new IOException();
                var editor=Path.Combine(Environment.SystemDirectory,"notepad.exe");
                using(var viewer=System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(
                    editor,"\""+log.FileName+"\""){UseShellExecute=false})){ }
            }
            catch(Exception e) when(e is IOException || e is System.ComponentModel.Win32Exception ||
                e is UnauthorizedAccessException || e is InvalidOperationException)
            {MessageBox.Show(T("로그 파일을 열 수 없어요.","Could not open the log.")+"\n"+log.FileName,AppName);}
        }
        bool Save(string language=null)
        {
            try{
                Directory.CreateDirectory(Path.GetDirectoryName(options));
                File.WriteAllLines(options,new[]{prior.ToString(),minutes.ToString(),language??Lang.Preference});
                return true;
            }
            catch(IOException){return false;}
            catch(UnauthorizedAccessException){return false;}
        }
        void StopCodex()
        {
            feed?.Dispose();feed=null;codexEvents=null;
        }
        void StopAntigravity()
        {
            if(bridge==null && !hookError)return;
            bridge?.Dispose();bridge=null;
            try{AgHooks.Set(false);hookError=false;} catch(Exception){hookError=true;}
        }
        void Select(Mode next,bool save=true)
        {
            if(next==mode && save && !hookError)return;
            ClearDemo();
            monitors.Select(next);
            if(mode==Mode.Timer){foreground?.Dispose();foreground=null;}
            else
            {
                if(foreground==null)foreground=new ForegroundWatch(Dispatcher,OnForeground);
                monitors.ForegroundChanged(Desktop.Foreground(),DateTime.UtcNow);
            }
            if(mode!=Mode.Timer)prior=mode;
            if(!mode.Includes(Mode.Codex))StopCodex();
            else if(feed==null)
            {
                // A retiring file watcher can only write into its own detached buffer.
                codexEvents=new ConcurrentQueue<Signal>();
                feed=new SessionFeed(SessionFeed.DefaultRoot,codexEvents.Enqueue);
            }
            if(!mode.Includes(Mode.Antigravity))StopAntigravity();
            else if(bridge==null)
            {
                try
                {
                    bridge=new AgBridge();
                    AgHooks.Set(true);hookError=false;
                }
                catch(Exception){bridge?.Dispose();bridge=null;hookError=true;}
            }
            if(save)Save();
            Update();
        }
        Dashboard NewPanel()=>new Dashboard(x=>Select(x),x=>{minutes=x;Save();Update();},
            Preview,Toggle,TimerClick,()=>panel.Hide());
        void ShowPanel()
        {
            if(panel==null)panel=NewPanel();
            UpdatePanel(DateTime.UtcNow);panel.Show();panel.Activate();
        }
        void UpdatePanel(DateTime now)
        {
            panel.Refresh(monitors,now,prior,minutes,feed?.Watching==true,bridge!=null,feed?.ReadError==true,hookError);
        }
        void TimerClick()
        {
            ClearDemo();
            var queue=monitors.Timer;
            if(queue.Deadline.HasValue || queue.Count>0)queue.Clear(T("타이머 취소","Timer cancelled"));
            else queue.StartTimer(DateTime.UtcNow,minutes);
            Update();
        }
        void OnForeground(Mode? front,DateTime when)
        {
            if(disposing || locked || sleeping || mode==Mode.Timer)return;
            int count=monitors.Count;
            monitors.ForegroundChanged(front,when);
            if(count!=monitors.Count)Update();
        }
        void Tick()
        {
            if(disposing)return;
            if(activate.WaitOne(0))ShowPanel();
            DateTime now=DateTime.UtcNow;
            if(now-clock>TimeSpan.FromSeconds(15) && !locked && !sleeping)
            {monitors.Resume(now);feed?.Recover();}
            clock=now;
            monitors.Collect(now,codexEvents,bridge);
            // An app may already be in front when the completion arrives.
            Mode? front=!locked && !sleeping && mode!=Mode.Timer && monitors.Count>0?Desktop.Foreground():null;
            monitors.Tick(now,front);
            if(monitors.Showing)ClearDemo();
            Update();
        }
        void Update()
        {
            if(disposing)return;
            DateTime now=DateTime.UtcNow;
            bool paused=monitors.Primary.Paused(now);
            string label=paused?ResumeLabel:BreakLabel;
            if(pause.Text!=label)pause.Text=label;
            bool timed=mode==Mode.Timer;
            pause.Available=!timed;
            int count=monitors.Count;
            string status=timed?(monitors.Timer.Deadline.HasValue?T("타이머 작동 중","Timer running"):T("타이머","Timer")):paused?T("30분 쉬는 중","Paused for 30 min"):
                count>0?T("답변 "+count+"건 대기 중",ReplyCount(count)+" waiting"):hookError?T("연결 확인 필요","Check connection"):
                feed!=null&&!feed.Watching?T("연결 대기","Connecting"):feed?.ReadError==true?T("신호 읽기 지연","Updates delayed"):T("감지 중","Monitoring");
            string text=AppName+" · "+(mode==Mode.Both?T("코덱스 + 안티그래비티","Codex + Antigravity"):mode.Name())+" · "+status;
            if(text!=statusText){tray.Text=text.Length<=63?text:text.Substring(0,62)+"…";statusText=text;}
            if((count>0)!=marked){marked=count>0;tray.Icon=marked?waiting:idle;}
            if(panel!=null && panel.IsVisible)UpdatePanel(now);
            bool changed=false;
            foreach(var c in channels)
            {
                bool active=mode.Includes(c.Source);
                if(c.OpenItem!=null)c.OpenItem.Available=active;
                c.ClearItem.Available=active;
                c.ClearItem.Enabled=c.Queue.Count>0 || c.Sample!=null || c.Queue.Deadline.HasValue;
                var desired=!active||locked||sleeping||c.Queue.Quiet(now)?null:c.Queue.Visible??c.Sample;
                if(desired==c.Shown)continue;
                changed=true;
                if(c.Popup==null)c.Order=++nextOrder;
                c.Popup?.Close();c.Popup=null;c.Shown=desired;
                if(desired==null)continue;
                Action<Round> preview=desired==c.Sample?r=>DemoStep(c,r):null;
                c.Popup=new Nudge(desired,c.Source,minutes,()=>Open(c,desired),()=>Later(c),()=>Dismiss(c),preview);
                if(preview==null)
                {
                    c.Popup.ContentRendered+=(sender,e)=>{
                        if(sender==c.Popup && c.Popup.IsVisible)log.Shown(c.Source,desired);
                    };
                }
                if(preview==null && now<verifyUntil)
                {
                    var popup=c.Popup;
                    string noticeName=c.Source+" "+desired.Round;
                    popup.ContentRendered+=(s,e)=>{
                        if(DateTime.UtcNow>=verifyUntil || popup!=c.Popup)return;
                        var bounds=new Rect(popup.Left,popup.Top,popup.ActualWidth,popup.ActualHeight);
                        var others=channels.Where(x=>x!=c && x.Popup?.IsVisible==true).Select(x=>x.Popup).ToArray();
                        bool overlap=others.Any(w=>bounds.IntersectsWith(new Rect(w.Left,w.Top,w.ActualWidth,w.ActualHeight)));
                        TraceNotice(noticeName+" rendered visible="+popup.IsVisible+" inWorkArea="+SystemParameters.WorkArea.Contains(bounds)
                            +" others="+others.Length+" overlap="+overlap+" width="+bounds.Width+" height="+bounds.Height);
                    };
                    popup.Closed+=(s,e)=>TraceNotice(noticeName+" closed");
                }
                c.Popup.Show();
            }
            if(changed)
            {
                Nudge below=null;
                foreach(var c in channels.OrderBy(x=>x.Order))
                    if(c.Popup!=null){c.Popup.StackAbove(below);below=c.Popup;}
            }
        }
        // Opt-in QA output only. No conversation content, identifiers, or file logging.
        void TraceNotice(string message)
        {
            if(DateTime.UtcNow>=verifyUntil)return;
            try {Console.WriteLine("{0:HH:mm:ss.fff} {1}",DateTime.Now,message);}
            catch(IOException){}
        }
        void ClearDemo(){foreach(var c in channels)c.Sample=null;}
        void DemoStep(Channel c,Round round)
        {
            c.Sample=new Notice(round,Array.Empty<Guid>(),DateTime.UtcNow);
            Update();
        }
        void Preview()
        {
            if(monitors.Showing)return;
            foreach(var c in channels)
                if(mode.Includes(c.Source))
                    c.Sample=new Notice(mode==Mode.Timer?Round.Timer:Round.First,Array.Empty<Guid>(),DateTime.UtcNow);
            Update();
        }
        void Later(Channel c)
        {
            if(c.Sample!=null)
                c.Sample=new Notice(Round.Snooze,Array.Empty<Guid>(),DateTime.UtcNow,c.Sample.Snoozes+1);
            else c.Queue.Snooze(DateTime.UtcNow);
            Update();
        }
        void Clear(Channel c)
        {
            c.Queue.Clear(c.Source==Mode.Timer?T("트레이에서 타이머 종료","Timer stopped from tray"):T("트레이에서 이번 알림 끄기","Cleared from tray"));
            if(c.Source==Mode.Timer){Select(prior);return;}
            c.Sample=null;Update();
        }
        void Dismiss(Channel c,bool confirmed=false)
        {
            if(c.Sample!=null)c.Sample=null;
            else if(c.Source==Mode.Timer)
            {
                c.Queue.Clear(confirmed?T("타이머 알림 확인","Timer acknowledged"):T("타이머 알림 닫기","Timer dismissed"));
                Select(prior);return;
            }
            else c.Queue.Dismiss();
            Update();
        }
        async void Open(Channel c,Notice clicked=null)
        {
            if(c.Sample!=null || c.Source==Mode.Timer){Dismiss(c,true);return;}
            var popup=c.Popup;
            bool Current()=>!disposing && !locked && !sleeping && mode.Includes(c.Source) &&
                (clicked==null || (c.Popup==popup && c.Queue.Visible==clicked));
            if(c.Opening || !Current())return;
            c.Opening=true;
            bool opened;
            try {opened=await Desktop.OpenAsync(c.Source,Current);}
            finally {c.Opening=false;}
            if(!Current())return;
            if(opened)
            {
                if(clicked!=null){c.Queue.Returned(clicked);Update();}
                return;
            }
            if(clicked!=null)log.Write(c.Source,T("복귀 버튼 · 앱 전환 실패","Return button · App activation failed"));
            if(c.Popup!=null && c.Popup.IsVisible)c.Popup.Failed();
            else MessageBox.Show(T(c.Source.Name()+" 창을 열 수 없어요. PC 앱이 실행 중인지 확인해 주세요.",
                "Could not open "+c.Source.Name()+". Check that the desktop app is running."),AppName);
        }
        void Toggle()
        {
            var now=DateTime.UtcNow;
            ClearDemo();monitors.Pause(now,!monitors.Primary.Paused(now));Update();
        }
        void LockChanged()
        {
            if(disposing) return;
            if(locked||sleeping){monitors.Suspend();ClearDemo();}
            else
            {
                monitors.Resume(DateTime.UtcNow);
                if(mode!=Mode.Timer)monitors.ForegroundChanged(Desktop.Foreground(),DateTime.UtcNow);
                feed?.Recover();
            }
            Update();
        }
        void OnSession(object sender,SessionSwitchEventArgs e)
        {
            if(e.Reason==SessionSwitchReason.SessionLock || e.Reason==SessionSwitchReason.SessionUnlock)
                Dispatcher.BeginInvoke(new Action(()=>{locked=e.Reason==SessionSwitchReason.SessionLock;LockChanged();}));
        }
        void OnPower(object sender,PowerModeChangedEventArgs e)
        {
            if(e.Mode==PowerModes.Suspend || e.Mode==PowerModes.Resume)
                Dispatcher.BeginInvoke(new Action(()=>{sleeping=e.Mode==PowerModes.Suspend;LockChanged();}));
        }
        protected override void OnExit(ExitEventArgs e)
        {
            disposing=true;
            foreground?.Dispose();
            SystemEvents.SessionSwitch-=OnSession;SystemEvents.PowerModeChanged-=OnPower;
            timer.Stop();
            foreach(var c in channels)c.Queue.Clear(T("프로그램 종료","App closed"));
            StopCodex();StopAntigravity();
            if(panel!=null) panel.ClosingApp=true;
            if(tray!=null){tray.Visible=false;tray.ContextMenuStrip.Dispose();tray.Dispose();}
            idle?.Dispose();waiting?.Dispose();
            base.OnExit(e);
        }
    }
}
