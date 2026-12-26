using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace AdeeboMeter
{
    // 26 Dec (Adeeb: too many tabs): a page that belongs to another one (FullView.Under) has no tab. This strip stands under the tabs
    // while such a page is open: the way back, and the page's own name
    sealed partial class FullView
    {
        DB backStrip; string backShown = "", journeyFrom = "";   /* journeyFrom: the page Journey was pressed on - Back goes there (Connections, a game, Check a destination) */
        string BackTo() { string p; if (!Under.TryGetValue(tab, out p)) return ""; return tab == "travel" && storyTarget != "" && journeyFrom != "" && tabNames.ContainsKey(journeyFrom) ? journeyFrom : p; }
        Control BuildBackStrip()
        {
            backStrip = new DB { Name = "backStrip", Dock = DockStyle.Top, Height = Sc(50), BackColor = Theme.Page, Visible = false };
            backStrip.Paint += delegate(object s, PaintEventArgs e) { Prep(e.Graphics); PaintBackStrip(e.Graphics); }; Wire(backStrip); return backStrip;
        }
        void BackShow()
        {
            if (tab != "travel") journeyFrom = ""; if (backStrip == null) return; string to = BackTo(); bool on = to != ""; if (backStrip.Visible != on) backStrip.Visible = on;
            /* a page opened for the first time gets its window then, and that moves it behind the strip: its own buttons went under it */
            if (on) { int at = leftPane.Controls.GetChildIndex(tabLine), me = leftPane.Controls.GetChildIndex(backStrip); if (me != at - 1) leftPane.Controls.SetChildIndex(backStrip, me < at ? at - 1 : at); }
            if (on && backShown != tab + ">" + to) { backShown = tab + ">" + to; backStrip.Invalidate(); }
        }
        void PaintBackStrip(Graphics g)
        {
            Begin(backStrip); string to = BackTo(); if (to == "") return;
            string back = L.T(tabNames[to][0]), name = L.T(tabNames[tab][0]); float w = backStrip.ClientSize.Width, bw = g.MeasureString(back, Draw.fHead).Width + 46 * S;
            var r = Kit.Back(g, tabNames[to][0], L.IsRtl ? w - 20 * S - bw : 20 * S, 7 * S, "home", false); ActNamed(backStrip, r, delegate { GoTab(to); }, back);
            var ns = g.MeasureString(name, Draw.fHead); using (var b = new SolidBrush(Theme.Sub)) g.DrawString(name, Draw.fHead, b, L.IsRtl ? r.X - 14 * S - ns.Width : r.Right + 14 * S, 7 * S + (36 * S - ns.Height) / 2);
        }
    }
}
