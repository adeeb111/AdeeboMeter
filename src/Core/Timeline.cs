// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Collections.Generic;
using System.Linq;

namespace AdeeboMeter
{
    // A small "what changed" log: only changes are recorded, kept for 2 hours (max 300 lines), in memory only.
    sealed class Timeline
    {
        public sealed class Ev { public DateTime T; public int Lv; public string Kind, Text; public DateTime Mono; public int Part = -1; }   /* Part (19 Dec, T4-10): which part of the path a verdict was about, 0 PC .. 3 DNS - read from the levels, never from the words */   /* T for showing the time; Mono for "how long ago" */
        readonly List<Ev> list = new List<Ev>(); readonly object k = new object();
        public void Clear() { lock (order) lock (k) list.Clear(); }   /* 22 Dec: "Delete all saved history" - recent events went on listing what was in memory */
        public void Add(int lv, string kind, string text) { Add(lv, kind, text, -1); }
        readonly object order = new object();   /* 19 Dec (T11-7): one event at a time from list to file to alert - two threads can't file them swapped; readers only wait on k */
        public void Add(int lv, string kind, string text, int part)
        {
            lock (order) AddInOrder(lv, kind, text, part);
        }
        void AddInOrder(int lv, string kind, string text, int part)
        {
            lock (k)
            {
                var now = DateTime.Now; var mono = Clock.Mono;
                // same text within 2 minutes: once - timed on the clock that never jumps (a DST or clock change must not hide events for an hour)
                if (list.Count > 0 && list[list.Count - 1].Text == text && (mono - list[list.Count - 1].Mono).TotalSeconds < 120) return;
                list.Add(new Ev { T = now, Lv = lv, Kind = kind, Text = text, Mono = mono, Part = part });
                var cut = mono.AddHours(-2); list.RemoveAll(e => e.Mono < cut);
                if (list.Count > 300) list.RemoveRange(0, list.Count - 300);
            }
            History.Event(lv, kind, text);   /* bug-hunt L-73: the file is written after the list's lock is let go */
            var ev = new Ev { T = DateTime.Now, Lv = lv, Kind = kind, Text = text };
            EventHook.After(ev);   /* alerts, calls and the kept history: each system has its own */
        }
        public List<Ev> Recent(int n) { lock (k) { var r = list.Skip(Math.Max(0, list.Count - n)).ToList(); r.Reverse(); return r; } }
        public static string Ago(DateTime t) { return Ago(DateTime.Now - t); }
        /* Callers that measured on Clock.Mono pass the span, so a clock or DST change can't stretch or shrink it */
        public static string Ago(TimeSpan d)
        {
            if (d < TimeSpan.Zero) d = TimeSpan.Zero;   /* never "-59 min" */
            return d.TotalSeconds < 60 ? ((int)d.TotalSeconds) + " s" : d.TotalMinutes < 60 ? ((int)d.TotalMinutes) + " min" : ((int)d.TotalHours) + " h " + d.Minutes + " min";
        }
    }
}
