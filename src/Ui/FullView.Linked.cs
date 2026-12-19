// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Linq;
using System.Windows.Forms;

namespace AdeeboMeter
{
    // Monitor -> Terminal -> Network Lab (24 Nov, Adeeb: "build it"): a finished investigation can be re-run as commands in
    // the shell (the line is typed in, not run - Enter is yours), and opened in Network Lab as your own network, drawn from what
    // was measured, ready to Break it. From a prompt, the shell's own "lab" command (FullView.Shell.cs) opens the same views.
    sealed partial class FullView
    {
        // the commands that check the same things again, as one line for the prompt
        static string GuideScript(GuideRun r)
        {
            string host = (r.Input ?? "").Trim();
            /* T87-5: a pasted address (https://site/path, site:8080) becomes the bare name the commands take */
            int sch = host.IndexOf("://", StringComparison.Ordinal); if (sch >= 0) host = host.Substring(sch + 3);
            int cut = host.IndexOfAny(new[] { '/', '?', '#' }); if (cut >= 0) host = host.Substring(0, cut);
            int at = host.LastIndexOf('@'); if (at >= 0) host = host.Substring(at + 1);
            if (host.StartsWith("[")) { int rb = host.IndexOf(']'); if (rb > 0) host = host.Substring(1, rb - 1); }
            else if (host.Count(ch => ch == ':') == 1) host = host.Substring(0, host.IndexOf(':'));
            if (r.Id == "site" && host != "" && host.IndexOfAny(new[] { ' ', ';', '|', '&', '>', '<', '$', '`', '"', '\'' }) < 0)
                return "dig " + host + " A ; ping " + host + " 10 ; curl -I https://" + host + " ; mtr " + host + " 1";
            switch (r.Id)
            {
                case "pc": return "cd /data/scripts ; ./system-check.sh";
                case "calls": return "cd /data/scripts ; ./call-check.sh";
                case "drops": return "cd /data/scripts ; ./wifi-check.sh";
                default: return "cd /data/scripts ; ./network-check.sh";
            }
        }
        // which Network Lab view fits the investigation: the measured path when one was traced, otherwise your network
        static string GuideLabView(string id)
        {
            switch (id)
            {
                case "drops": case "calls": return "wifi";
                case "vpn": return "vpn";
                default: return LabViews.HasPath() ? "path" : "lan";
            }
        }
        // opens Terminal with the line typed at the prompt, the caret at its end
        void ShellPrefill(string line)
        {
            tab = "shell"; ShowTab(); SyncNav();
            BeginInvoke((Action)delegate
            {
                if (term == null || term.IsDisposed) return;
                term.Input = line ?? ""; term.Caret = term.Input.Length; term.Invalidate(); term.Focus();
            });
        }
    }
}
