using System.Linq;
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Automation;

using static ReturnBell.Lang;

namespace ReturnBell
{
    internal static class Ui
    {
        internal static Brush Paint(string color)
        {
            var b=(SolidColorBrush)new BrushConverter().ConvertFromString(color); b.Freeze(); return b;
        }
        internal static readonly Brush Paper=Paint("#22232b"), Ink=Paint("#f6f6fb"), Muted=Paint("#b9bad0"),
            Lilac=Paint("#c1b8ff"), Border=Paint("#454653"), Purple=Paint("#6251da"),
            Gray=Paint("#343540"), Mint=Paint("#71dabc"), Peach=Paint("#ffca8d");
        static readonly ControlTemplate Shape=(ControlTemplate)XamlReader.Parse(@"
<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='Button'>
 <Border Name='Bg' CornerRadius='9' Background='{TemplateBinding Background}' Padding='{TemplateBinding Padding}'
  BorderBrush='Transparent' BorderThickness='1'>
  <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center' RecognizesAccessKey='True'/>
 </Border>
 <ControlTemplate.Triggers>
  <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='Bg' Property='BorderBrush' Value='#9794bc'/></Trigger>
  <Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='Bg' Property='BorderBrush' Value='#e4dcff'/></Trigger>
  <Trigger Property='IsPressed' Value='True'><Setter TargetName='Bg' Property='Opacity' Value='0.75'/></Trigger>
  <Trigger Property='IsEnabled' Value='False'><Setter TargetName='Bg' Property='Opacity' Value='0.55'/></Trigger>
 </ControlTemplate.Triggers>
</ControlTemplate>");
        static readonly ControlTemplate Choice=(ControlTemplate)XamlReader.Parse(@"
<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='RadioButton'>
 <Border x:Name='Bg' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' Background='{TemplateBinding Background}' BorderBrush='#494b5b' BorderThickness='1' CornerRadius='9'>
  <StackPanel Orientation='Horizontal' HorizontalAlignment='Center' VerticalAlignment='Center'>
   <Border Name='Ring' Width='14' Height='14' Margin='0,0,7,0' CornerRadius='7' BorderBrush='#9699af' BorderThickness='1' Visibility='{Binding Tag, RelativeSource={RelativeSource TemplatedParent}}'>
    <Ellipse Name='Dot' Width='8' Height='8' Fill='Transparent'/>
   </Border>
   <ContentPresenter Name='Label' VerticalAlignment='Center' TextElement.Foreground='#dedfeb'/>
  </StackPanel>
 </Border>
 <ControlTemplate.Triggers>
  <Trigger Property='IsChecked' Value='True'>
   <Setter TargetName='Bg' Property='Background' Value='#393557'/>
   <Setter TargetName='Bg' Property='BorderBrush' Value='#9c8ff4'/>
   <Setter TargetName='Ring' Property='BorderBrush' Value='#b4a6ff'/>
   <Setter TargetName='Dot' Property='Fill' Value='#ad9dff'/>
   <Setter TargetName='Label' Property='TextElement.Foreground' Value='#d1caff'/>
   <Setter Property='FontWeight' Value='Bold'/>
  </Trigger>
  <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='Bg' Property='BorderBrush' Value='#b4a6ff'/></Trigger>
  <Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='Bg' Property='BorderBrush' Value='White'/></Trigger>
 </ControlTemplate.Triggers>
</ControlTemplate>");
        internal static Grid Choices(string[] values,int selected,Action<int> choose,bool radio)
        {
            var g=new Grid {Height=40,Margin=new Thickness(-3,17,-3,0)};
            for(int i=0;i<values.Length;i++)
            {
                int n=i;
                var weight=radio?new double[]{86,126,74,102}[i]:1;
                g.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(weight,GridUnitType.Star)});
                var r=new RadioButton {Content=values[i],FontSize=13,Cursor=Cursors.Hand,
                    Background=radio?Brushes.Transparent:Gray,Template=Choice,Tag=radio?Visibility.Visible:Visibility.Collapsed,
                    Margin=new Thickness(3,0,3,0),IsChecked=i==selected};
                r.Click+=(s,e)=>choose(n);
                Grid.SetColumn(r,i);g.Children.Add(r);
            }
            return g;
        }
        internal static void Select(Grid g,int i)
        {
            var choice=(RadioButton)g.Children[i];
            if(choice.IsChecked!=true)choice.IsChecked=true;
        }
        internal static TextBlock Text(string s,double size=14,Brush fg=null,bool strong=false)
        {
            return new TextBlock {Text=s,FontSize=size,FontWeight=strong?FontWeights.Bold:FontWeights.Normal,
                Foreground=fg??Ink,VerticalAlignment=VerticalAlignment.Center,TextWrapping=TextWrapping.Wrap};
        }
        internal static Button Button(string label,Action action,bool main=false)
        {
            var b=new Button {Content=label,Background=main?Purple:Gray,Foreground=Ink,Template=Shape,FontSize=14,
                FontWeight=FontWeights.SemiBold,MinHeight=42,Padding=new Thickness(12,6,12,6),Cursor=Cursors.Hand};
            b.Click+=(s,e)=>action();
            return b;
        }
        internal static Grid Pair(UIElement left,UIElement right,bool split=false)
        {
            var g=new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});
            g.ColumnDefinitions.Add(new ColumnDefinition{Width=split?new GridLength(1,GridUnitType.Star):GridLength.Auto});
            Grid.SetColumn(right,1); g.Children.Add(left); g.Children.Add(right);
            return g;
        }
        internal static Grid Heading(Action close,string name,TextBlock tag,bool compact)
        {
            var icon=new Border{Background=compact?Paint("#383558"):Purple,Width=compact?30:36,Height=compact?30:36,
                CornerRadius=new CornerRadius(10),Margin=new Thickness(0,0,10,0),
                Child=new Path{Data=Geometry.Parse("M 8 2 L 2 8 L 8 14 M 2 8 L 13 8 Q 19 8 19 14 L 19 17"),
                    Stroke=compact?Lilac:Ink,StrokeThickness=2.2,StrokeLineJoin=PenLineJoin.Round,
                    StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,
                    HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center}};
            var row=new StackPanel{Orientation=Orientation.Horizontal};
            row.Children.Add(icon);row.Children.Add(Text(AppName,compact?16:21,Ink,true));
            var x=Button("\uE8BB",close);
            x.FontFamily=new FontFamily("Segoe MDL2 Assets");x.FontSize=13;
            x.Width=32;x.MinHeight=32;x.Padding=new Thickness(2);x.Background=Brushes.Transparent;
            x.Foreground=Muted;x.ToolTip=name;AutomationProperties.SetName(x,name);
            var right=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(0,0,-5,0)};
            tag.Margin=new Thickness(0,0,6,0);
            right.Children.Add(tag);right.Children.Add(x);
            return Pair(row,right);
        }
        internal static StackPanel Frame(Window w, double width, int pad)
        {
            w.Width=width;w.SizeToContent=SizeToContent.Height;w.ResizeMode=ResizeMode.NoResize;
            w.WindowStyle=WindowStyle.None;w.AllowsTransparency=true;w.Background=Brushes.Transparent;
            w.FontFamily=new FontFamily(T("Pretendard, Malgun Gothic","Segoe UI"));w.Foreground=Ink;w.UseLayoutRounding=true;
            TextOptions.SetTextFormattingMode(w,TextFormattingMode.Display);
            var stack=new StackPanel();
            w.Content=new Border{BorderThickness=new Thickness(1),BorderBrush=Border,CornerRadius=new CornerRadius(18),
                Background=Paper,Padding=new Thickness(pad,pad-3,pad,pad),Child=stack};
            return stack;
        }
    }

    internal sealed class Nudge : Window
    {
        readonly TextBlock caption;
        Nudge below;
        internal Nudge(Notice n,Mode mode,int minutes,Action open,Action later,Action dismiss,Action<Round> step=null)
        {
            Title=T("복귀각 알림","ReturnGak alert");ShowActivated=false;ShowInTaskbar=false;Topmost=true;
            WindowStartupLocation=WindowStartupLocation.Manual;
            SourceInitialized+=(s,e)=>Desktop.Passive(this);
            var root=Ui.Frame(this,390,18);
            string name=mode.Name(),title,body,tag;
            switch(n.Round)
            {
                case Round.Three:
                    tag=T("3분 경과","3 min");title=T("이제 저도 좀 봐주시죠?","Got a second for me?");
                    body=T(name+"에서 답변이 온 지 3분 됐어요.",name+" replied three minutes ago.");break;
                case Round.Five:
                    tag=T("5분 경과","5 min");title=T("영상은 재밌으신가 봐요?","Good video, huh?");
                    body=T(name+"에서 벌써 5분째 기다리고 있어요.",name+" has been waiting for five minutes.");break;
                case Round.Last:
                    tag=T("마지막 알림","Last call");title=T("저희 오늘 같이 일하는 거 맞죠?","Still working together today?");
                    body=T(name+" 답변이 온 지 10분이나 됐어요.",name+" replied ten minutes ago.");break;
                case Round.Timer:
                    tag=T("타이머","Timer");title=T("이제 일하러 가실까요?","Ready to get back to work?");
                    body=T(minutes+"분만 쉬신다고 하셨어요. 제가 기억합니다.","You said "+minutes+" minutes. I was counting.");break;
                case Round.Snooze:
                    tag=T("다시 알림 ","Snooze ")+n.Snoozes+"/2";
                    title=n.Snoozes==2?T("저도 이제 양보는 끝이에요.","That's the last snooze."):T("약속하신 2분이 지났어요.","Your two minutes are up.");
                    body=n.Snoozes==2?T("이번에는 정말 일하러 가시죠.","Back to work for real this time?"):T("딱 2분만 더라고 하셨는데요.","You did say just two more minutes.");break;
                default:
                    tag=T("첫 알림","First alert");title=T(name+" 답변 왔어요.",name+" just replied.");
                    body=T("다음 영상 누르시기 전에 잠깐만요.","Before you hit play on the next one…");break;
            }
            if(step!=null)tag=PreviewLabel;
            else if(n.Threads.Length>1)tag+="  ·  "+ReplyCount(n.Threads.Length);
            if(mode!=Mode.Timer)tag=name+"  ·  "+tag;
            root.Children.Add(Ui.Heading(dismiss,step==null?T("이번 알림 종료","Dismiss alert"):T("미리보기 닫기","Close preview"),Ui.Text(tag,12,Ui.Lilac,true),true));
            if(step!=null && mode!=Mode.Timer && n.Round!=Round.Snooze)
                root.Children.Add(Ui.Choices(Labels.Alerts.Select(MinutesText).ToArray(),(int)n.Round,i=>step((Round)i),false));
            var main=Ui.Text(title,19,Ui.Ink,true);
            main.Margin=new Thickness(0,16,0,5);root.Children.Add(main);
            caption=Ui.Text(body,14,Ui.Muted);root.Children.Add(caption);
            var go=Ui.Button(T("네, 이제 일할게요 ㅜ","OK, back to work"),open,true);
            go.ToolTip=step!=null?T("미리보기 닫기","Close preview"):mode==Mode.Timer?T("타이머 종료","End timer"):OpenLabel(name);
            FrameworkElement buttons=go;
            if(n.Snoozes<2)
            {
                var snooze=Ui.Button(n.Snoozes==0?T("2분만 더요","2 more min"):T("진짜 2분만 더요","Just 2 more"),later);
                snooze.MinWidth=132;snooze.Margin=new Thickness(9,0,0,0);
                buttons=Ui.Pair(go,snooze);
            }
            buttons.Margin=new Thickness(0,19,0,0);root.Children.Add(buttons);
            SizeChanged+=(s,e)=>Place();
            Loaded+=(s,e)=>Place();
            Left=SystemParameters.WorkArea.Right-Width-16;
            Top=SystemParameters.WorkArea.Bottom-225;
        }
        internal void StackAbove(Nudge other)
        {
            below=other;Place();
        }
        void Place()
        {
            var box=SystemParameters.WorkArea;
            double x=box.Right-ActualWidth-16;
            double y=box.Bottom-ActualHeight-16;
            if(below!=null)
            {
                double above=below.Top-ActualHeight-10;
                if(above>=box.Top || below.Left-ActualWidth-10<box.Left)y=above;
                else x=below.Left-ActualWidth-10;
            }
            Left=Math.Max(box.Left,x);Top=Math.Max(box.Top,y);
        }
        internal void Failed()
        {caption.Foreground=Ui.Peach;caption.Text=T("창으로 이동할 수 없어요. 직접 열어 주세요.","Please switch to the app manually.");}
    }

    internal sealed class Dashboard : Window
    {
        readonly TextBlock heading=Ui.Text("",21,Ui.Ink,true), hint=Ui.Text("",13,Ui.Muted);
        readonly TextBlock notes=Ui.Text("",13,Ui.Lilac),digits=Ui.Text("",26,Ui.Lilac,true);
        readonly TextBlock tag=Ui.Text("",12,Ui.Mint,true);
        readonly TextBlock firstLabel=Ui.Text("",13,Ui.Muted),secondLabel=Ui.Text("",13,Ui.Muted);
        readonly TextBlock firstValue=Ui.Text("",14,Ui.Ink,true),secondValue=Ui.Text("",14,Ui.Ink,true);
        readonly Button secondary,primary;
        readonly CheckBox login;
        readonly Grid modes,times,clock;
        readonly StackPanel ai;
        internal bool ClosingApp;
        Mode current;
        internal Dashboard(Action<Mode> choose,Action<int> duration,Action preview,Action toggle,
                           Action timer,Action hide)
        {
            Title=AppName;WindowStartupLocation=WindowStartupLocation.CenterScreen;
            var root=Ui.Frame(this,428,22);
            var header=Ui.Heading(hide,T("트레이에 숨기기","Hide to tray"),tag,false);
            header.MouseLeftButtonDown+=(s,e)=>{if(e.LeftButton==MouseButtonState.Pressed) DragMove();};
            root.Children.Add(header);
            modes=Ui.Choices(new[]{Mode.Codex.Name(),Mode.Antigravity.Name(),Mode.Both.Name(),Mode.Timer.Name()},0,i=>choose((Mode)i),true);
            root.Children.Add(modes);
            heading.Margin=new Thickness(0,18,0,5);root.Children.Add(heading);root.Children.Add(hint);
            ai=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
            var plan=Ui.Pair(firstLabel,firstValue);
            plan.Margin=new Thickness(0,0,0,10);ai.Children.Add(plan);
            ai.Children.Add(Ui.Pair(secondLabel,secondValue));
            times=Ui.Choices(Labels.Minutes.Select(MinutesText).ToArray(),1,i=>duration(Labels.Minutes[i]),false);
            times.Margin=new Thickness(-3,0,-3,0); times.VerticalAlignment=VerticalAlignment.Center;
            clock=Ui.Pair(Ui.Text(T("남은 시간","Time left"),14,Ui.Muted),digits);
            var cell=new Grid();
            cell.Children.Add(ai);cell.Children.Add(times);cell.Children.Add(clock);
            root.Children.Add(new Border{Height=79,Background=Ui.Paint("#2c2d39"),CornerRadius=new CornerRadius(12),
                Padding=new Thickness(15,10,15,10),Margin=new Thickness(0,16,0,15),Child=cell});
            root.Children.Add(notes);
            login=new CheckBox{Foreground=Ui.Ink,FontSize=13,Content=T("Windows 로그인 시 트레이에서 시작","Start in the tray when I sign in to Windows"),
                VerticalContentAlignment=VerticalAlignment.Center,Padding=new Thickness(5,0,0,0),
                Margin=new Thickness(0,14,0,18)};
            try {login.IsChecked=Desktop.AutoStart();} catch {login.IsEnabled=false;}
            login.Click+=(s,e)=>{
                try {Desktop.AutoStart(login.IsChecked==true);}
                catch {login.IsChecked=!login.IsChecked;MessageBox.Show(this,T("시작 프로그램 설정을 변경할 수 없습니다.","Could not update the startup setting."),AppName);}
            };
            root.Children.Add(login);
            secondary=Ui.Button(BreakLabel,()=>{if(current==Mode.Timer)preview();else toggle();});
            secondary.Margin=new Thickness(0,0,5,0);
            primary=Ui.Button(PreviewLabel,()=>{if(current==Mode.Timer)timer();else preview();},true);
            primary.Margin=new Thickness(5,0,0,0);
            root.Children.Add(Ui.Pair(secondary,primary,true));
            KeyDown+=(s,e)=>{if(e.Key==Key.Escape)hide();};
            Closing+=(s,e)=>{if(!ClosingApp){e.Cancel=true;hide();}};
        }

        internal void Refresh(Monitors watches,DateTime now,Mode prior,int minutes,
                              bool codexReady,bool agReady,bool readError,bool hookError)
        {
            current=watches.Selected;
            var mode=current;
            var q=watches.Primary;
            bool both=mode==Mode.Both;
            bool timed=mode==Mode.Timer, active=timed && (q.Deadline.HasValue || q.Count>0), paused=q.Paused(now);
            bool connected=(!mode.Includes(Mode.Codex)||codexReady) && (!mode.Includes(Mode.Antigravity)||agReady);
            bool partial=both && codexReady!=agReady;
            bool error=hookError || readError;
            Ui.Select(modes,(int)mode);Ui.Select(times,Array.IndexOf(Labels.Minutes,minutes));
            ai.Visibility=timed?Visibility.Collapsed:Visibility.Visible;
            times.Visibility=timed&&!active?Visibility.Visible:Visibility.Collapsed;
            clock.Visibility=active?Visibility.Visible:Visibility.Collapsed;
            if(active)
            {
                double seconds=Math.Ceiling(((q.Deadline??q.ManualDue??now)-now).TotalSeconds);
                digits.Text=TimeSpan.FromSeconds(Math.Max(0,seconds)).ToString(@"mm\:ss");
            }
            tag.Text=timed?(active?T("●  타이머 작동 중","●  Timer running"):T("타이머","Timer")):
                paused?T("잠시 멈춤","Paused"):partial?T("한 앱만 감지 중","One app active"):
                !connected?T("연결 대기","Connecting"):
                hookError?T("연결 확인 필요","Check connection"):
                readError?T("읽기 지연","Delayed"):T("●  감지 중","●  Monitoring");
            tag.Foreground=timed||(!paused&&connected&&!error)?Ui.Mint:Ui.Peach;
            var target=partial?(codexReady?Mode.Codex:Mode.Antigravity).Name():mode.Name();
            if(timed)
            {
                heading.Text=!active?T("몇 분 뒤에 불러드릴까요?","How long is your break?"):
                    q.Count>0?T("이제 일하러 가실까요?","Ready to get back to work?"):
                    T("편하게 쉬다 오세요.","Enjoy your break.");
                hint.Text=T("시간이 되면 바로 알려드릴게요.","We'll let you know when time is up.");
                notes.Text=prior==Mode.Both?T("복귀하면 두 앱을 다시 감지해요.","Both apps resume when you return."):
                    T("복귀하면 "+prior.Name()+" 감지를 다시 켜요.",prior.Name()+" monitoring resumes when you return.");
            }
            else
            {
                if(paused)heading.Text=T("알림을 잠시 쉬고 있어요","Alerts are paused");
                else if(watches.Count>0)heading.Text=T("확인할 답변이 "+ReplyCount(watches.Count)+" 있어요",ReplyCount(watches.Count)+" waiting");
                else if(!connected && !partial)heading.Text=both?T("두 앱의 연결을 기다려요","Connecting to both apps"):
                    T(target+" 연결 대기","Connecting to "+target);
                else if(both && !partial)heading.Text=T("두 앱의 답변을 기다려요","Waiting for replies");
                else heading.Text=T(target+" 답변을 기다려요","Waiting for "+target);
                hint.Text=paused?q.Next(now):
                    both && watches.Count>0?Mode.Codex.Name()+" "+watches.Codex.Count+T("건","")+"   ·   "+
                        Mode.Antigravity.Name()+" "+watches.Antigravity.Count+T("건",""):
                    hookError?T("안티그래비티 연결 설정을 확인해 주세요.","Check your Antigravity hook settings."):
                    !connected?T("코덱스 PC 앱에서 대화를 시작해 주세요.","Start a chat in the Codex desktop app."):
                    both?T("코덱스와 안티그래비티를 함께 감지해요.","Monitoring Codex and Antigravity together."):q.Next(now);
                notes.Text=both?T("한 앱을 3초간 보면 그 앱의 알림만 멈춰요.","Stay in an app for 3s to clear only its alerts."):
                    T(mode.Name()+" 창에 3초 머물면 알림이 멈춰요.","Stay in "+mode.Name()+" for 3s to clear its alerts.");
            }
            bool details=both && !paused && (watches.Count>0 || !connected || error);
            firstLabel.Text=details?Mode.Codex.Name():T("답변 후 알림","Alerts after a reply");
            secondLabel.Text=details?Mode.Antigravity.Name():T("다시 알림","Snooze");
            firstValue.Text=details?State(watches.Codex,now,codexReady,readError):T("1 · 3 · 5 · 10분","1 · 3 · 5 · 10 min");
            secondValue.Text=details?State(watches.Antigravity,now,agReady,hookError):T("2분씩 최대 2회","2 min, up to twice");
            firstValue.Foreground=details && (!codexReady||readError)?Ui.Peach:Ui.Ink;
            secondValue.Foreground=details && (!agReady||hookError)?Ui.Peach:Ui.Ink;
            secondary.Content=timed?PreviewLabel:paused?ResumeLabel:BreakLabel;
            primary.Content=timed?(active?T("타이머 취소","Cancel timer"):
                T(minutes+"분 타이머 시작","Start "+minutes+" min timer")):PreviewLabel;
        }
        static string State(Reminder q,DateTime now,bool ready,bool error)
        {
            if(q.Count>0)return q.Next(now);
            if(!ready)return T("연결 확인 필요","Check connection");
            return error?T("신호 읽기 지연","Updates delayed"):T("답변 대기 중","Waiting for a reply");
        }
    }
}
