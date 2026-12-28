// AdeeboMeter - part of the source; see src/Program.cs for the overview and docs/THEORY-OF-EVERYTHING.md for the story.
using System;
using System.Linq;

namespace AdeeboMeter
{
    // the last so many readings of one thing (NaN = no answer)
    sealed class Ring
    {
        readonly double[] a; int n, head; readonly object k = new object();
        public Ring(int size) { a = new double[size]; }
        public void Clear() { lock (k) { n = 0; head = 0; } }
        public void Add(double v) { lock (k) { a[head] = v; head = (head + 1) % a.Length; if (n < a.Length) n++; } }
        double At(int back) { return a[((head - 1 - back) % a.Length + a.Length) % a.Length]; }
        public double Last { get { lock (k) return n == 0 ? double.NaN : At(0); } }
        public double[] Values(int max)
        {
            lock (k)
            {
                int c = Math.Min(n, max); double[] r = new double[c];
                for (int i = 0; i < c; i++) r[i] = At(c - 1 - i);
                return r;
            }
        }
        // the middle value, NaN left out (NaN when nothing was measured)
        public static double Middle(double[] v)
        {
            var x = (v ?? new double[0]).Where(d => !double.IsNaN(d)).OrderBy(d => d).ToArray(); if (x.Length == 0) return double.NaN;
            return x.Length % 2 == 1 ? x[x.Length / 2] : (x[x.Length / 2 - 1] + x[x.Length / 2]) / 2;
        }
        public double Avg(int last)
        {
            lock (k)
            {
                int m = Math.Min(last, n), c = 0; double s = 0;
                for (int i = 0; i < m; i++) { double v = At(i); if (!double.IsNaN(v)) { s += v; c++; } }
                return c == 0 ? double.NaN : s / c;
            }
        }
        public double Max(int last)
        {
            lock (k)
            {
                int m = Math.Min(last, n); double r = double.NaN;
                for (int i = 0; i < m; i++) { double v = At(i); if (!double.IsNaN(v) && (double.IsNaN(r) || v > r)) r = v; }
                return r;
            }
        }
        public double Sum(int last)
        {
            lock (k)
            {
                int m = Math.Min(last, n); double s = 0;
                for (int i = 0; i < m; i++) { double v = At(i); if (!double.IsNaN(v)) s += v; }
                return s;
            }
        }
        public double Jitter(int last)
        {
            lock (k)
            {
                int m = Math.Min(last, n), c = 0; double s = 0, prev = double.NaN;
                for (int i = m - 1; i >= 0; i--)
                {
                    double v = At(i); if (double.IsNaN(v)) continue;
                    if (!double.IsNaN(prev)) { s += Math.Abs(v - prev); c++; }
                    prev = v;
                }
                return c == 0 ? double.NaN : s / c;
            }
        }
    }
}
