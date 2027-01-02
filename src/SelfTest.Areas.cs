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
            Hunt1Tests(T, sb, M); Hunt2Tests(T, sb, M); Hunt3Tests(T, sb, M); Hunt4Tests(T, sb, M); Hunt5Tests(T, sb, M); KnowsTests(T, sb, M); ChainTests(T, sb, M);
            R119AskTests(T, sb, M); AskModelTests(T, sb, M); MachinesTests(T, sb, M); R119CoreTests(T, sb, M); R119ChecksATests(T, sb, M); R119ChecksBTests(T, sb, M); R119ShellTests(T, sb, M); R119PagesTests(T, sb, M); R119DesignTests(T, sb, M); R119SecurityTests(T, sb, M); PrivacyTests(T, sb, M); LeafNetTests(T, sb, M); LeafProtoTests(T, sb, M); LeafPcTests(T, sb, M); LeafCoreTests(T, sb, M); LeafPagesTests(T, sb, M); LeafPages2Tests(T, sb, M); LeafWordsTests(T, sb, M); OvernightTests(T, sb, M); VerdictTests(T, sb, M); R119GapsTests(T, sb, M); R119TimeTests(T, sb, M); R119NumbersTests(T, sb, M); R119AgentsTests(T, sb, M); R119WebTests(T, sb, M); R119Break2Tests(T, sb, M); R119RosaTests(T, sb, M); R119WordingTests(T, sb, M); R119SituationTests(T, sb, M); R119TermTests(T, sb, M); R119AskUserTests(T, sb, M); R119SumsTests(T, sb, M); R119MikaTests(T, sb, M); R119TruthTests(T, sb, M); R119ToolsTests(T, sb, M); R119AnswersTests(T, sb, M);   /* 21 Dec: the 1.1.9 release review, one file per area (SelfTest.R119*.cs) */
            R119LastTests(T, sb, M);   /* 22 Dec: the last fixes before 1.1.9 (SelfTest.R119Last.cs) */
            R119EngineTests(T, sb, M);   /* 22 Dec: the engine behind AI & Agents (SelfTest.R119Engine.cs) */
            R119KeepTests(T, sb, M);   /* 22 Dec: deleted stays deleted, off stays off, one model rule (SelfTest.R119Keep.cs) */
            R119RankTests(T, sb, M);   /* 22 Dec: what leads an answer (SelfTest.R119Rank.cs) */
            R119CountsTests(T, sb, M);   /* 22 Dec: the token counts and the AI folders (SelfTest.R119Counts.cs) */
            R119StoreTests(T, sb, M);   /* 22 Dec: the Microsoft Store copy (SelfTest.R119Store.cs) */
            LayoutTests(T, sb, M);   /* 2 Dec: narrow windows, the top line, the onboarding order (SelfTest.Layout.cs) */
            Fix19Tests(T, sb, M);   /* 19 Dec: the confirmed bugs fixed before 1.1.9 (SelfTest.Fix19.cs) */
            Pc19aTests(T, sb, M); Pc19bTests(T, sb, M); Pc19cTests(T, sb, M); Pc19dTests(T, sb, M); Pc19eTests(T, sb, M); LedgerTests(T, sb, M);   /* 19 Dec PC review: one file per area (SelfTest.Pc19*.cs) */
        }
        static partial void R119AskTests(Action<string, Action> T, StringBuilder sb, Monitor M);
        static partial void R119CoreTests(Action<string, Action> T, StringBuilder sb, Monitor M);
        static partial void R119ChecksATests(Action<string, Action> T, StringBuilder sb, Monitor M);
        static partial void R119ChecksBTests(Action<string, Action> T, StringBuilder sb, Monitor M);
        static partial void R119ShellTests(Action<string, Action> T, StringBuilder sb, Monitor M);
        static partial void R119PagesTests(Action<string, Action> T, StringBuilder sb, Monitor M);
        static partial void R119DesignTests(Action<string, Action> T, StringBuilder sb, Monitor M);
        static partial void R119SecurityTests(Action<string, Action> T, StringBuilder sb, Monitor M);
        static partial void PrivacyTests(Action<string, Action> T, StringBuilder sb, Monitor M);
        static partial void LeafNetTests(Action<string, Action> T, StringBuilder sb, Monitor M);
        static partial void LeafProtoTests(Action<string, Action> T, StringBuilder sb, Monitor M);
        static partial void LeafPcTests(Action<string, Action> T, StringBuilder sb, Monitor M);
        static partial void OvernightTests(Action<string, Action> T, StringBuilder sb, Monitor M);
        static partial void LeafCoreTests(Action<string, Action> T, StringBuilder sb, Monitor M);
        static partial void LeafPagesTests(Action<string, Action> T, StringBuilder sb, Monitor M);
        static partial void LeafPages2Tests(Action<string, Action> T, StringBuilder sb, Monitor M);
        static partial void LeafWordsTests(Action<string, Action> T, StringBuilder sb, Monitor M);   /* 1 Jan 2027: every verdict read by six hunters - one file each */
        static partial void VerdictTests(Action<string, Action> T, StringBuilder sb, Monitor M);
        static partial void AskModelTests(Action<string, Action> T, StringBuilder sb, Monitor M);
        static partial void R119GapsTests(Action<string, Action> T, StringBuilder sb, Monitor M);
        static partial void R119TimeTests(Action<string, Action> T, StringBuilder sb, Monitor M);
        static partial void R119NumbersTests(Action<string, Action> T, StringBuilder sb, Monitor M);
        static partial void R119TermTests(Action<string, Action> T, StringBuilder sb, Monitor M);
        static partial void R119AgentsTests(Action<string, Action> T, StringBuilder sb, Monitor M);
        static partial void R119WebTests(Action<string, Action> T, StringBuilder sb, Monitor M);
        static partial void R119Break2Tests(Action<string, Action> T, StringBuilder sb, Monitor M);
        static partial void R119AskUserTests(Action<string, Action> T, StringBuilder sb, Monitor M);
        static partial void R119SumsTests(Action<string, Action> T, StringBuilder sb, Monitor M);
        static partial void R119MikaTests(Action<string, Action> T, StringBuilder sb, Monitor M);
        static partial void R119TruthTests(Action<string, Action> T, StringBuilder sb, Monitor M);
        static partial void R119ToolsTests(Action<string, Action> T, StringBuilder sb, Monitor M);
        static partial void MachinesTests(Action<string, Action> T, StringBuilder sb, Monitor M);
        static partial void R119RosaTests(Action<string, Action> T, StringBuilder sb, Monitor M);
        static partial void R119WordingTests(Action<string, Action> T, StringBuilder sb, Monitor M);
        static partial void R119SituationTests(Action<string, Action> T, StringBuilder sb, Monitor M);
        static partial void R119AnswersTests(Action<string, Action> T, StringBuilder sb, Monitor M);
        static partial void R119EngineTests(Action<string, Action> T, StringBuilder sb, Monitor M);
        static partial void R119KeepTests(Action<string, Action> T, StringBuilder sb, Monitor M);
        static partial void R119RankTests(Action<string, Action> T, StringBuilder sb, Monitor M);
        static partial void R119CountsTests(Action<string, Action> T, StringBuilder sb, Monitor M);
        static partial void R119StoreTests(Action<string, Action> T, StringBuilder sb, Monitor M);
        static partial void R119LastTests(Action<string, Action> T, StringBuilder sb, Monitor M);
        static partial void Fix19Tests(Action<string, Action> T, StringBuilder sb, Monitor M);
        static partial void Pc19aTests(Action<string, Action> T, StringBuilder sb, Monitor M); static partial void Pc19bTests(Action<string, Action> T, StringBuilder sb, Monitor M);
        static partial void Pc19cTests(Action<string, Action> T, StringBuilder sb, Monitor M); static partial void Pc19dTests(Action<string, Action> T, StringBuilder sb, Monitor M);
        static partial void Pc19eTests(Action<string, Action> T, StringBuilder sb, Monitor M);
        static partial void LedgerTests(Action<string, Action> T, StringBuilder sb, Monitor M);
        static partial void ChainTests(Action<string, Action> T, StringBuilder sb, Monitor M);
        // the 1.1.8 PC-session hunt (1 Dec): one file per area, SelfTest.Hunt<N>.cs
        static partial void Hunt1Tests(Action<string, Action> T, StringBuilder sb, Monitor M);
        static partial void Hunt2Tests(Action<string, Action> T, StringBuilder sb, Monitor M);
        static partial void Hunt3Tests(Action<string, Action> T, StringBuilder sb, Monitor M);
        static partial void Hunt4Tests(Action<string, Action> T, StringBuilder sb, Monitor M);
        static partial void Hunt5Tests(Action<string, Action> T, StringBuilder sb, Monitor M);
        static partial void KnowsTests(Action<string, Action> T, StringBuilder sb, Monitor M);
        static partial void CoreTests(Action<string, Action> T, StringBuilder sb, Monitor M);
        static partial void ShellTests(Action<string, Action> T, StringBuilder sb, Monitor M);
        static partial void LabWidgetTests(Action<string, Action> T, StringBuilder sb, Monitor M);
        static partial void SiteTests(Action<string, Action> T, StringBuilder sb, Monitor M);
        static partial void PhoneTests(Action<string, Action> T, StringBuilder sb, Monitor M);
        static partial void I18nTests(Action<string, Action> T, StringBuilder sb, Monitor M);
        static partial void PerfTests(Action<string, Action> T, StringBuilder sb, Monitor M);
        static partial void DataTests(Action<string, Action> T, StringBuilder sb, Monitor M);
        static partial void LayoutTests(Action<string, Action> T, StringBuilder sb, Monitor M);
    }
}