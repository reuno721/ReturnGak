using System.Globalization;

namespace ReturnBell
{
    internal static class Lang
    {
        // Read the UI culture (Windows display language), not the user's number/date format.
        internal static string Preference {get; private set;}="auto";
        internal static bool English {get; private set;}=CultureInfo.CurrentUICulture.TwoLetterISOLanguageName!="ko";
        internal static void Apply(string preference)
        {
            Preference=preference=="ko" || preference=="en"?preference:"auto";
            English=Preference=="auto"?CultureInfo.CurrentUICulture.TwoLetterISOLanguageName!="ko":Preference=="en";
        }
        internal static string T(string ko,string en)=>English?en:ko;
        internal static string AppName=>T("복귀각","ReturnGak");
        internal static string MinutesText(int value)=>value+T("분"," min");
        internal static string ReplyCount(int count)=>English
            ? count+(count==1?" reply":" replies")
            : count+"건";
        internal static string PreviewLabel=>T("알림 미리보기","Preview alert");
        internal static string BreakLabel=>T("30분 쉬기","Pause for 30 min");
        internal static string ResumeLabel=>T("다시 켜기","Resume");
        internal static string OpenLabel(string name)=>English?"Open "+name:name+" 열기";
    }
}
