using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using Microsoft.Win32;

namespace ReturnBell
{
    // Watch only foreground window changes. No keyboard, mouse or window title data.
    internal sealed class ForegroundWatch : IDisposable
    {
        const uint EventSystemForeground=0x0003;
        delegate void WinEventProc(IntPtr hook,uint evt,IntPtr window,int obj,int child,uint thread,uint timestamp);
        [DllImport("user32.dll")] static extern IntPtr SetWinEventHook(uint first,uint last,IntPtr module,
            WinEventProc callback,uint process,uint thread,uint flags);
        [DllImport("user32.dll")] static extern bool UnhookWinEvent(IntPtr hook);
        readonly WinEventProc callback;
        IntPtr handle;
        internal bool Listening=>handle!=IntPtr.Zero;
        internal ForegroundWatch(Dispatcher dispatcher,Action<Mode?,DateTime> changed)
        {
            callback=(hook,evt,window,obj,child,thread,timestamp)=>{
                if(!Listening || dispatcher.HasShutdownStarted)return;
                int elapsed=unchecked(Environment.TickCount-(int)timestamp);
                var when=DateTime.UtcNow.AddMilliseconds(-Math.Max(0,elapsed));
                // Keep the event HWND even when focus moves again before dispatch.
                dispatcher.BeginInvoke(new Action(()=>{
                    if(Listening)changed(Desktop.Identify(window),when);
                }));
            };
            handle=SetWinEventHook(EventSystemForeground,EventSystemForeground,IntPtr.Zero,callback,0,0,0);
        }
        public void Dispose()
        {
            if(Listening)UnhookWinEvent(handle);
            handle=IntPtr.Zero;
        }
    }

    internal static class Desktop
    {
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr w,out int pid);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr w);
        [DllImport("user32.dll")] static extern bool IsWindow(IntPtr w);
        [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr w,int how);
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr w);
        [DllImport("user32.dll",EntryPoint="GetWindowLongW")] static extern int GetLong(IntPtr h,int index);
        [DllImport("user32.dll",EntryPoint="SetWindowLongW")] static extern int SetLong(IntPtr h,int index,int value);
        static IntPtr checkedHandle;
        static int checkedPid;
        static Mode? recognized;
        static DateTime validUntil;

        internal static void Passive(Window window)
        {
            IntPtr h=new WindowInteropHelper(window).Handle;
            const int exStyle=-20, noActivate=0x08000000, toolWindow=0x80;
            SetLong(h,exStyle,GetLong(h,exStyle)|noActivate|toolWindow);
        }
        static bool Match(Process p,Mode mode)
        {
            try
            {
                if(mode==Mode.Timer) return false;
                if(mode==Mode.Antigravity)
                    return p.ProcessName.Equals("Antigravity",StringComparison.OrdinalIgnoreCase)
                        && p.MainModule.FileVersionInfo.ProductName=="Antigravity";
                if(!p.ProcessName.Equals("ChatGPT",StringComparison.OrdinalIgnoreCase)
                    && !p.ProcessName.Equals("Codex",StringComparison.OrdinalIgnoreCase)) return false;
                var exe=p.MainModule;
                return string.Equals(exe.FileVersionInfo.ProductName,"Codex",StringComparison.OrdinalIgnoreCase)
                    || exe.FileName.IndexOf(@"\WindowsApps\OpenAI.Codex_",StringComparison.OrdinalIgnoreCase)>=0;
            }
            catch(Exception ex) when(ex is InvalidOperationException || ex is System.ComponentModel.Win32Exception
                || ex is NotSupportedException || ex is IOException){return false;}
        }
        internal static Mode? Foreground()=>Identify(GetForegroundWindow());
        internal static Mode? Identify(IntPtr h)
        {
            if(h==IntPtr.Zero || GetWindowThreadProcessId(h,out var pid)==0) return null;
            if(h==checkedHandle && pid==checkedPid && DateTime.UtcNow<validUntil) return recognized;
            checkedHandle=h;checkedPid=pid;validUntil=DateTime.UtcNow.AddSeconds(10);
            recognized=null;
            try
            {
                using(var p=Process.GetProcessById(pid))
                {
                    if(Match(p,Mode.Codex))recognized=Mode.Codex;
                    else if(Match(p,Mode.Antigravity))recognized=Mode.Antigravity;
                }
            }
            catch(ArgumentException){}
            return recognized;
        }
        internal static IntPtr Target(Mode mode=Mode.Codex)
        {
            if(mode!=Mode.Codex && mode!=Mode.Antigravity) return IntPtr.Zero;
            foreach(var name in mode==Mode.Antigravity?new[]{"Antigravity"}:new[]{"ChatGPT","Codex"})
            {
                Process[] list=Process.GetProcessesByName(name);
                try
                {
                    foreach(var p in list)
                    {
                        try { var h=p.MainWindowHandle; if(h!=IntPtr.Zero && Match(p,mode)) return h; }
                        catch(InvalidOperationException){}
                        catch(System.ComponentModel.Win32Exception){}
                    }
                }
                finally {foreach(var p in list) p.Dispose();}
            }
            return IntPtr.Zero;
        }
        internal static async Task<bool> OpenAsync(Mode mode,Func<bool> current)
        {
            var hwnd=Target(mode);
            if(hwnd==IntPtr.Zero) return false;
            var previous=GetForegroundWindow();
            // SW_RESTORE is queued on the target's UI thread. Wait without blocking our popup.
            if(IsIconic(hwnd))
            {
                ShowWindowAsync(hwnd,9);
                for(int i=0;i<20 && IsIconic(hwnd);i++)
                {
                    await Task.Delay(40);
                    if(!current())return false;
                }
            }
            // A foreground request can finish asynchronously. Retry once, never over a new app.
            for(int attempt=0;attempt<2;attempt++)
            {
                if(!current() || !IsWindow(hwnd) || IsIconic(hwnd))return false;
                var front=GetForegroundWindow();
                if(front==hwnd)return true;
                if(front!=IntPtr.Zero && front!=previous)return Foreground()==mode;
                SetForegroundWindow(hwnd);
                if(GetForegroundWindow()==hwnd && !IsIconic(hwnd))return true;
                await Task.Delay(120);
            }
            return current() && !IsIconic(hwnd) && Foreground()==mode;
        }

        const string RunPath=@"Software\Microsoft\Windows\CurrentVersion\Run";
        internal static bool AutoStart()
        {
            using(var run=Registry.CurrentUser.OpenSubKey(RunPath)) return run?.GetValue("복귀각") is string;
        }
        internal static void AutoStart(bool enabled)
        {
            using(var run=Registry.CurrentUser.CreateSubKey(RunPath))
            {
                if(enabled) run.SetValue("복귀각","\""+System.Windows.Forms.Application.ExecutablePath+"\" --tray");
                else run.DeleteValue("복귀각",false);
            }
        }

        internal static string InstanceKey
        {
            get { return @"Local\ReturnBell."+System.Security.Principal.WindowsIdentity.GetCurrent().User.Value; }
        }
    }
}
