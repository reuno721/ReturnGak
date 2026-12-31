using System;
namespace ReturnBell
{
    internal static class LiveCheck
    {
        static int Main()
        {
            try {Console.WriteLine(AgBridge.Diagnostic());return 0;}
            catch(System.IO.FileNotFoundException){Console.WriteLine("No Antigravity listener");return 1;}
        }
    }
}
