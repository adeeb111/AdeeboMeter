// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;

namespace AdeeboMeter
{
    // 21 Dec (Adeeb: "yes build it", AI page 6A, 6C, 7A): each agent connection through AppDoor on the Now tab - "Waiting for
    // approval" while AppDoor's yes card asks for it, how long it waited for the person's yes, and where its time went (calls,
    // running, waiting for a yes, refused, timed out). Read only from AppDoor's own records (AppDoorHost.Conns: its history and
    // jobs), every 2 s while the page is open; nothing from a conversation or session file.
    //
    //   Agent connections - through AppDoor, since AdeeboMeter started
    //   Claude Code                         [Waiting for approval]
    //   12 calls · ran 41 s · waited for a yes 1m · 1 refused
    //   [=========running=========|==waiting==]
    sealed partial class FullView
    {
        List<AppDoorHost.Conn> aiConns = new List<AppDoorHost.Conn>(); string aiConnSig = ""; DateTime aiConnNext = DateTime.MinValue;
        /* true when what the card shows changed */
        bool AiDoorTick()
        {
            if (DateTime.UtcNow < aiConnNext) return false;
            aiConnNext = DateTime.UtcNow.AddSeconds(2);
            List<AppDoorHost.Conn> l;
            try { l = AppDoorHost.Conns(); } catch (Exception e) { if (e is OutOfMemoryException) throw; l = new List<AppDoorHost.Conn>(); }
            string sig = string.Join("|", l.Select(c => c.Name + c.Asking + c.Calls + "," + c.Refused + "," + c.TimedOut + "," + c.WaitMs / 1000 + "," + c.RanMs / 1000));
            aiConns = l; if (sig == aiConnSig) return false; aiConnSig = sig; return true;
        }
        static string AiSecs(long ms) { return ms < 60000 ? (ms / 1000).ToString(CultureInfo.CurrentCulture) + " s" : AiDur(TimeSpan.FromMilliseconds(ms)); }
        float AiConnections(Graphics g, float x, float y, float w)
        {
            if (!AppDoorHost.Ready) return y - 14 * S;
            var l = aiConns.Take(8).ToList(); float rowH = 62 * S;
            var c = AiCard(g, x, y, w, 44 * S + (l.Count == 0 ? 24 * S : l.Count * rowH)); float ix = c.X + 14 * S, iw = c.Width - 28 * S, iy = c.Y + 12 * S;
            AiLabel(g, "link", L.T("Agent connections") + " - " + L.T("through AppDoor, since AdeeboMeter started"), ix, iy); iy += 28 * S;
            using (var ink = new SolidBrush(Theme.Ink)) using (var muted = new SolidBrush(Theme.Muted)) using (var ln = new Pen(Theme.Line2))
            using (var nowrap = new StringFormat(StringFormatFlags.NoWrap) { Trimming = StringTrimming.EllipsisCharacter })
            {
                if (l.Count == 0) { g.DrawString(L.T("No agent has used AppDoor since AdeeboMeter started."), Draw.fBody, muted, new RectangleF(ix, iy, iw, 20 * S), nowrap); return c.Bottom; }
                foreach (var a in l)
                {
                    g.DrawLine(ln, ix, iy, ix + iw, iy);
                    float pillW = 0;
                    if (a.Asking)
                    {
                        string wt = L.T("Waiting for approval"); var ws = g.MeasureString(wt, Draw.fSmall);
                        var pr = new RectangleF(ix + iw - ws.Width - 18 * S, iy + 6 * S, ws.Width + 18 * S, 22 * S); pillW = pr.Width + 8 * S;
                        Theme.Fill(g, pr, 11 * S, Theme.LvSoft(1)); using (var pb = new SolidBrush(Theme.LvText(1))) g.DrawString(wt, Draw.fSmall, pb, pr.X + 9 * S, pr.Y + 3 * S);
                    }
                    g.DrawString(a.Name, Draw.fBodyB, ink, new RectangleF(ix, iy + 7 * S, iw - pillW, 20 * S), nowrap);
                    var parts = new List<string> { a.Calls == 1 ? L.T("1 call") : string.Format(L.T("{0} calls"), a.Calls), string.Format(L.T("ran {0}"), AiSecs(a.RanMs)), string.Format(L.T("waited for a yes {0}"), AiSecs(a.WaitMs)) };
                    if (a.Refused > 0) parts.Add(string.Format(L.T("{0} refused"), a.Refused));
                    if (a.TimedOut > 0) parts.Add(string.Format(L.T("{0} timed out"), a.TimedOut));
                    using (var sb = new SolidBrush(a.Refused + a.TimedOut > 0 ? Theme.LvText(1) : Theme.Muted)) g.DrawString(string.Join(" · ", parts), Draw.fSmall, sb, new RectangleF(ix, iy + 29 * S, iw, 18 * S), nowrap);
                    /* where its time went: running, then waiting for the person's yes */
                    var tr = new RectangleF(ix, iy + 50 * S, iw, 5 * S); Theme.Fill(g, tr, 2.5f * S, Theme.Track);
                    long all = a.RanMs + a.WaitMs;
                    if (all > 0)
                    {
                        float rf = (float)a.RanMs / all;
                        if (a.RanMs > 0) Theme.Fill(g, new RectangleF(tr.X, tr.Y, Math.Max(3 * S, tr.Width * rf), tr.Height), 2.5f * S, AiBar);
                        if (a.WaitMs > 0) Theme.Fill(g, new RectangleF(tr.X + tr.Width * rf, tr.Y, Math.Max(3 * S, tr.Width * (1 - rf)), tr.Height), 2.5f * S, Theme.LvText(1));
                    }
                    iy += rowH;
                }
            }
            return c.Bottom;
        }
    }
}
