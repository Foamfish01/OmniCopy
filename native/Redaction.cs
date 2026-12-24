using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;

namespace OmniCopy {
    // These patterns suggest areas for inspection, never a guarantee that a screenshot is safe.
    internal static class Redaction {
        static readonly Regex Suggest =
            new Regex(@"[a-z0-9._%+-]{1,64}@[a-z0-9.-]{1,128}\.[a-z]{2,24}|(?<![0-9])(?:\+?86-?)?1[3-9][0-9]-" +
                      @"?[0-9]{4}-?[0-9]{4}(?![0-9])|(?<![0-9])[0-9]{15,19}x?(?![0-9])",
                      RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(150));
        static string Compact(string value) {
            var text = new StringBuilder();
            foreach (char c in value.Normalize(NormalizationForm.FormKC))
                if (!char.IsWhiteSpace(c))
                    text.Append(c);
            return text.ToString();
        }
        internal static Rect[] Find(Reading reading, string query, int width, int height, Rect clip) {
            if (reading == null || reading.Lines == null || reading.Width < 1 || reading.Height < 1)
                return new Rect[0];
            string key = Compact(query);
            double sx = (double)width / reading.Width, sy = (double)height / reading.Height;
            var results = new List<Rect>();
            foreach (var line in reading.Lines) {
                // Keep an index into OCR words as whitespace and full-width glyphs normalize.
                // Match within lines only, and cover entire words even for partial keyword hits.
                var text = new StringBuilder();
                var index = new List<int>();
                for (int i = 0; i < line.Length; i++) {
                    var token = Compact(line[i].Value);
                    text.Append(token);
                    for (int k = 0; k < token.Length; k++)
                        index.Add(i);
                }
                string row = text.ToString();
                int start = 0, last = -1;
                while (start < row.Length) {
                    int at, length;
                    if (key.Length == 0) {
                        Match match = Suggest.Match(row, start);
                        if (!match.Success)
                            break;
                        at = match.Index;
                        length = match.Length;
                    } else {
                        at = row.IndexOf(key, start, StringComparison.OrdinalIgnoreCase);
                        if (at < 0)
                            break;
                        length = key.Length;
                    }
                    start = at + length;
                    int first = index[at], end = index[start - 1];
                    if (last == end)
                        continue;
                    last = end;
                    var r = Rect.Empty;
                    for (int i = first; i <= end; i++) {
                        var word = line[i];
                        r.Union(new Rect(word.Left * sx, (word.Middle - word.Height * .5) * sy,
                                         (word.Right - word.Left) * sx, word.Height * sy));
                    }
                    double margin = Math.Max(2, Math.Min(10, r.Height * .14));
                    var area =
                        new Rect(new Point(Math.Floor(r.Left - margin), Math.Floor(r.Top - margin)),
                                 new Point(Math.Ceiling(r.Right + margin), Math.Ceiling(r.Bottom + margin)));
                    area.Intersect(clip);
                    if (!area.IsEmpty && area.Width > 0 && area.Height > 0)
                        results.Add(area);
                }
            }
            return results.ToArray();
        }
    }
}
