using System;
using System.Text;

namespace AdeeboMeter
{
    // QA round (29 Nov): each area keeps its own checks in its own file (SelfTest.<Area>.cs), so fixes made side by side
    // never fight over SelfTest.cs. An area without a file costs nothing: an unimplemented partial method is compiled away.
    static partial class SelfTest
    {
        static void AreaTests(Action<string, Action> T, StringBuilder sb, Monitor M)
        {
            CoreTests(T, sb, M); ShellTests(T, sb, M); LabWidgetTests(T, sb, M); SiteTests(T, sb, M);
            PhoneTests(T, sb, M); I18nTests(T, sb, M); PerfTests(T, sb, M); DataTests(T, sb, M);
        }
        static partial void CoreTests(Action<string, Action> T, StringBuilder sb, Monitor M);
        static partial void ShellTests(Action<string, Action> T, StringBuilder sb, Monitor M);
        static partial void LabWidgetTests(Action<string, Action> T, StringBuilder sb, Monitor M);
        static partial void SiteTests(Action<string, Action> T, StringBuilder sb, Monitor M);
        static partial void PhoneTests(Action<string, Action> T, StringBuilder sb, Monitor M);
        static partial void I18nTests(Action<string, Action> T, StringBuilder sb, Monitor M);
        static partial void PerfTests(Action<string, Action> T, StringBuilder sb, Monitor M);
        static partial void DataTests(Action<string, Action> T, StringBuilder sb, Monitor M);
    }
}