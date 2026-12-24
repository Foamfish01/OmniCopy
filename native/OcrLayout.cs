using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace OmniCopy {
    internal sealed class Reading {
        internal readonly string Text;
        internal readonly string[][] Rows;
        internal readonly OcrLayout.Word[][] Lines;
        internal readonly int Width, Height;
        internal Reading(string text, string[][] rows, OcrLayout.Word[][] lines = null, int width = 0,
                         int height = 0) {
            Text = text;
            Rows = rows;
            Lines = lines;
            Width = width;
            Height = height;
        }
    }

    // Rebuild simple, horizontally aligned tables from Windows OCR word bounds.
    // Require repeated column starts so prose is not automatically split into a grid.
    internal static class OcrLayout {
        internal sealed class Word {
            internal readonly double Left, Right, Middle, Height;
            internal readonly string Value;

            internal Word(string value, double x, double y, double w, double h) {
                Value = value;
                Left = x;
                Right = x + w;
                Middle = y + h * 0.5;
                Height = h;
            }
        }

        internal static string Join(string line) {
            return Regex.Replace(line, @"(?<=[\u3400-\u9fff]) +(?=[\u3400-\u9fff，。！？；、])", "");
        }

        internal static string CellText(string text) {
            // OCR can split a decimal point into its own word. Leave prose and IDs untouched.
            return Regex.Replace(Join(text), @"^([-+]?[0-9]+)\s*[.．]\s*([0-9]+)$", "$1.$2");
        }

        static List<Word> Cells(IEnumerable<Word> line, double gap) {
            var cells = new List<Word>();
            var parts = new List<string>();
            double start = 0, right = 0;
            foreach (var word in line.OrderBy(w => w.Left)) {
                if (parts.Count > 0 && word.Left - right > gap) {
                    cells.Add(new Word(CellText(string.Join(" ", parts)), start, 0, right - start, 0));
                    parts.Clear();
                }
                if (parts.Count == 0)
                    start = word.Left;
                if (parts.Count > 0 && word.Left - right < gap * 0.25 &&
                    Regex.IsMatch(parts.Last(), @"^\d+$") && Regex.IsMatch(word.Value, @"^\d+$"))
                    parts[parts.Count - 1] += word.Value;
                else
                    parts.Add(word.Value);
                right = word.Right;
            }
            if (parts.Count > 0)
                cells.Add(new Word(CellText(string.Join(" ", parts)), start, 0, right - start, 0));
            return cells;
        }

        internal static string[][] Detect(IEnumerable<Word> source) {
            var words =
                source.Where(w => w.Height > 0 && !string.IsNullOrWhiteSpace(w.Value)).Take(4001).ToList();
            if (words.Count < 4 || words.Count > 4000)
                return null;
            double unit = words.Select(w => w.Height).OrderBy(h => h).ElementAt(words.Count / 2);
            var lines = new List<List<Word>>();
            foreach (var word in words.OrderBy(w => w.Middle)) {
                if (lines.Count == 0 || word.Middle - lines.Last()[0].Middle > unit * 0.68)
                    lines.Add(new List<Word>());
                lines.Last().Add(word);
            }
            var rows = lines.Select(line => Cells(line, unit * 1.4)).ToList();
            var multi = rows.Where(r => r.Count > 1).ToList();
            if (multi.Count < 2 || multi.Count < rows.Count * 0.6)
                return null;

            // Pick a representative row, then require a majority of rows to align.
            int width = multi.GroupBy(r => r.Count)
                            .OrderByDescending(g => g.Count())
                            .ThenByDescending(g => g.Key)
                            .First()
                            .Key;
            if (width > 30)
                return null;
            var template = multi.First(r => r.Count == width);
            var result = new List<string[]>();
            int confident = 0;
            foreach (var line in rows) {
                var cells = Enumerable.Repeat("", width).ToArray();
                bool aligned = true;
                int last = -1;
                foreach (var cell in line) {
                    int index = 0;
                    double min = double.MaxValue;
                    for (int i = 0; i < width; i++) {
                        double error = Math.Min(Math.Abs(template[i].Left - cell.Left),
                                                Math.Abs(template[i].Right - cell.Right));
                        error = Math.Min(
                            error, Math.Abs(template[i].Left + template[i].Right - cell.Left - cell.Right) / 2);
                        if (error < min) {
                            min = error;
                            index = i;
                        }
                    }
                    if (min > unit * 1.5 || index <= last)
                        aligned = false;
                    index = Math.Max(index, last);
                    cells[index] = (cells[index] + " " + cell.Value).Trim();
                    last = index;
                }
                if (aligned && line.Count >= 2)
                    confident++;
                result.Add(cells);
            }
            return confident >= 2 && confident >= rows.Count * 0.6 ? result.ToArray() : null;
        }
    }
}
