using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;

namespace OmniCopy {
    // Write a real .xlsx without installing Office. Spreadsheet formulas are never inferred from user text.
    internal static class Workbook {
        const string Sheet = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        const string Rel = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        static readonly Regex Number =
            new Regex(@"^-?(?:0|[1-9][0-9]*)(?:\.[0-9]+)?\z", RegexOptions.CultureInvariant);
        static readonly Regex Escape = new Regex(@"_x[0-9a-fA-F]{4}_|[\x00-\x08\x0B\x0C\x0E-\x1F\uFFFE\uFFFF]");

        internal static void Save(string path, IEnumerable<string[]> rows) {
            string target = Path.GetFullPath(path);
            string temp = Path.Combine(Path.GetDirectoryName(target),
                                       ".omnicopy-" + Guid.NewGuid().ToString("N") + ".tmp");
            try {
                using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    Write(file, rows);
                if (File.Exists(target))
                    File.Replace(temp, target, null);
                else {
                    try {
                        File.Move(temp, target);
                    } catch (IOException ex) {
                        // Some virtualized volumes reject renames even in a single folder.
                        // Copy only when creating a new file, never truncate an existing book.
                        if ((ex.HResult & 0xffff) != 650)
                            throw;
                        File.Copy(temp, target, false);
                    }
                }
            } finally {
                if (File.Exists(temp))
                    File.Delete(temp);
            }
        }
        internal static string Column(int n) {
            string name = "";
            for (; n > 0; n = (n - 1) / 26)
                name = (char)('A' + (n - 1) % 26) + name;
            return name;
        }
        static void Part(ZipArchive zip, string name, string xml) {
            using (var writer = new StreamWriter(zip.CreateEntry(name).Open(), new UTF8Encoding(false)))
                writer.Write(xml);
        }
        internal static void Write(Stream target, IEnumerable<string[]> rows) {
            var data = rows.ToList();
            if (data.Count == 0 || data.Count > 1048576 || data.Any(row => row.Length > 16384))
                throw new InvalidDataException("请检查表格是否为空或超出 Excel 的行列限制。");
            int count = data.Max(row => row.Length);
            var widths = Enumerable.Repeat(12, count).ToArray();
            foreach (var row in data.Take(100))
                for (int i = 0; i < row.Length; i++) {
                    int width = 2;
                    foreach (char c in row[i] ?? "") {
                        width += c > 127 ? 2 : 1;
                        if (width >= 62)
                            break;
                    }
                    widths[i] = Math.Max(widths[i], width);
                }
            using (var zip = new ZipArchive(target, ZipArchiveMode.Create, true)) {
                Part(zip, "[Content_Types].xml",
                     @"<Types xmlns=""http://schemas.openxmlformats.org/package/2006/content-types"">
                  <Default Extension=""rels"" ContentType=""application/vnd.openxmlformats-package.relationships+xml""/>
                  <Default Extension=""xml"" ContentType=""application/xml""/>
                  <Override PartName=""/xl/workbook.xml"" ContentType=""application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml""/>
                  <Override PartName=""/xl/worksheets/sheet1.xml"" ContentType=""application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml""/>
                  <Override PartName=""/xl/styles.xml"" ContentType=""application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml""/>
                </Types>");
                const string start =
                    "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">";
                Part(zip, "_rels/.rels",
                     start + "<Relationship Id=\"rId1\" Type=\"" + Rel +
                         "/officeDocument\" Target=\"xl/workbook.xml\"/></Relationships>");
                Part(zip, "xl/workbook.xml",
                     "<workbook xmlns=\"" + Sheet + "\" xmlns:r=\"" + Rel +
                         ("\"><sheets><sheet name=\"OmniCopy\" sheetId=\"1\" " +
                          "r:id=\"rId1\"/></sheets></workbook>"));
                Part(zip, "xl/_rels/workbook.xml.rels",
                     start + "<Relationship Id=\"rId1\" Type=\"" + Rel +
                         "/worksheet\" Target=\"worksheets/sheet1.xml\"/><Relationship Id=\"rId2\" Type=\"" +
                         Rel + "/styles\" Target=\"styles.xml\"/></Relationships>");
                Part(zip, "xl/styles.xml",
                     @"<styleSheet xmlns=""http://schemas.openxmlformats.org/spreadsheetml/2006/main"">
                  <fonts count=""1""><font><sz val=""11""/><name val=""Calibri""/></font></fonts>
                  <fills count=""3""><fill><patternFill patternType=""none""/></fill><fill><patternFill patternType=""gray125""/></fill><fill><patternFill patternType=""solid""><fgColor rgb=""FFEAF3FF""/><bgColor indexed=""64""/></patternFill></fill></fills>
                  <borders count=""1""><border/></borders>
                  <cellStyleXfs count=""1""><xf numFmtId=""0"" fontId=""0"" fillId=""0"" borderId=""0""/></cellStyleXfs>
                  <cellXfs count=""3""><xf xfId=""0""/><xf xfId=""0"" applyAlignment=""1""><alignment vertical=""center"" wrapText=""1""/></xf><xf xfId=""0"" fillId=""2"" applyFill=""1"" applyAlignment=""1""><alignment vertical=""center"" wrapText=""1""/></xf></cellXfs>
                  <cellStyles count=""1""><cellStyle name=""Normal"" xfId=""0"" builtinId=""0""/></cellStyles>
                </styleSheet>");
                using (var stream = zip.CreateEntry("xl/worksheets/sheet1.xml").Open()) using (
                    var xml = XmlWriter.Create(stream,
                                               new XmlWriterSettings { Encoding = new UTF8Encoding(false) })) {
                    xml.WriteStartElement("worksheet", Sheet);
                    xml.WriteStartElement("cols");
                    for (int i = 0; i < count; i++) {
                        string col = (i + 1).ToString(CultureInfo.InvariantCulture);
                        xml.WriteStartElement("col");
                        xml.WriteAttributeString("min", col);
                        xml.WriteAttributeString("max", col);
                        xml.WriteAttributeString("width", widths[i].ToString(CultureInfo.InvariantCulture));
                        xml.WriteAttributeString("customWidth", "1");
                        xml.WriteEndElement();
                    }
                    xml.WriteEndElement();
                    xml.WriteStartElement("sheetData");
                    int n = 0;
                    foreach (var row in data) {
                        var index = (++n).ToString(CultureInfo.InvariantCulture);
                        xml.WriteStartElement("row");
                        xml.WriteAttributeString("r", index);
                        for (int i = 0; i < row.Length; i++) {
                            string s = row[i] ?? "";
                            if (s.Length > 32767)
                                throw new InvalidDataException(
                                    "单元格超过 Excel 的字符限制，请拆分文本或导出 TXT。");
                            xml.WriteStartElement("c");
                            xml.WriteAttributeString("r", Column(i + 1) + index);
                            xml.WriteAttributeString("s", n % 2 == 0 ? "2" : "1");
                            // Keep IDs with leading zeroes and long identifiers byte-for-byte as text.
                            if (s.Length <= 15 && Number.IsMatch(s)) {
                                xml.WriteAttributeString("t", "n");
                                xml.WriteElementString("v", s);
                            } else {
                                xml.WriteAttributeString("t", "inlineStr");
                                xml.WriteStartElement("is");
                                xml.WriteStartElement("t");
                                xml.WriteAttributeString("xml", "space", "http://www.w3.org/XML/1998/namespace",
                                                         "preserve");
                                xml.WriteString(Escape.Replace(
                                    s, m => m.Length == 1 ? " " : "_x005F_" + m.Value.Substring(1)));
                                xml.WriteEndElement();
                                xml.WriteEndElement();
                            }
                            xml.WriteEndElement();
                        }
                        xml.WriteEndElement();
                    }
                    xml.WriteEndElement();
                    xml.WriteEndElement();
                }
            }
        }
    }
}
