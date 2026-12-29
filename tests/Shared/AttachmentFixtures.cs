// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Globalization;
using System.IO.Compression;
using System.Text;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;
using A = DocumentFormat.OpenXml.Drawing;
using P = DocumentFormat.OpenXml.Presentation;
using S = DocumentFormat.OpenXml.Spreadsheet;
using W = DocumentFormat.OpenXml.Wordprocessing;

namespace ContextIndex.Tests.Shared;

/// <summary>
/// Attachment files generated for tests (no third-party documents): PDF (PdfPig's writer), Word, PowerPoint and Excel (Open XML SDK), images
/// (PNG with real pixels, JPEG/GIF/WebP/BMP headers), an encrypted PDF and malformed or hostile files.
/// </summary>
public static class AttachmentFixtures
{
    /// <summary>A PDF with one page per text (lines separated by '\n'), optional title in the metadata.</summary>
    public static byte[] Pdf(IReadOnlyList<string> pages, string? title = null)
    {
        var builder = new PdfDocumentBuilder();
        if (title is not null) builder.DocumentInformation.Title = title;
        var font = builder.AddStandard14Font(Standard14Font.Helvetica);
        foreach (var text in pages)
        {
            var page = builder.AddPage(595, 842);
            var y = 800.0;
            foreach (var line in text.Split('\n'))
            {
                if (line.Length > 0) page.AddText(line, 11, new PdfPoint(40, y), font);
                y -= 16;
                if (y < 40) break;
            }
        }
        return builder.Build();
    }

    /// <summary>
    /// A PDF whose trailer names a standard security handler with a user password: readers cannot open it without the password (the /O and /U
    /// entries do not match the empty password).
    /// </summary>
    public static byte[] EncryptedPdf()
    {
        var hex = string.Concat(Enumerable.Range(0, 32).Select(i => ((i * 37 + 11) % 256).ToString("X2", CultureInfo.InvariantCulture)));
        return RawPdf(
        [
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] >>",
            $"<< /Filter /Standard /V 1 /R 2 /O <{hex}> /U <{hex}> /P -44 >>",
        ], "/Encrypt 4 0 R /ID [<0123456789ABCDEF0123456789ABCDEF> <0123456789ABCDEF0123456789ABCDEF>]");
    }

    /// <summary>A minimal PDF from object bodies (1-based object numbers, root 1 0 R) with a correct cross-reference table.</summary>
    public static byte[] RawPdf(IReadOnlyList<string> objects, string extraTrailer = "")
    {
        var sb = new StringBuilder("%PDF-1.4\n");
        var offsets = new List<int>();
        var length = sb.Length;
        for (var i = 0; i < objects.Count; i++)
        {
            offsets.Add(length);
            var entry = string.Create(CultureInfo.InvariantCulture, $"{i + 1} 0 obj\n{objects[i]}\nendobj\n");
            sb.Append(entry);
            length += Encoding.ASCII.GetByteCount(entry);
        }
        var xref = length;
        sb.Append(CultureInfo.InvariantCulture, $"xref\n0 {objects.Count + 1}\n0000000000 65535 f \n");
        foreach (var offset in offsets) sb.Append(offset.ToString("D10", CultureInfo.InvariantCulture)).Append(" 00000 n \n");
        sb.Append(CultureInfo.InvariantCulture, $"trailer\n<< /Size {objects.Count + 1} /Root 1 0 R {extraTrailer} >>\nstartxref\n{xref}\n%%EOF\n");
        return Encoding.ASCII.GetBytes(sb.ToString());
    }

    /// <summary>
    /// A PDF whose page tree is <paramref name="levels"/> nodes deep with one page at the bottom. Readers that follow the tree with recursion
    /// end their stack on it (PdfPig in-process ends the whole process); the engine's reader refuses it (more than 1,024 levels).
    /// </summary>
    public static byte[] NestedPageTreePdf(int levels) => RawPdf(
    [
        "<< /Type /Catalog /Pages 2 0 R >>",
        .. Enumerable.Range(0, levels).Select(i =>
            string.Create(CultureInfo.InvariantCulture, $"<< /Type /Pages /Kids [{i + 3} 0 R] /Count 1{(i > 0 ? $" /Parent {i + 1} 0 R" : "")} >>")),
        string.Create(CultureInfo.InvariantCulture, $"<< /Type /Page /Parent {levels + 1} 0 R /MediaBox [0 0 200 200] >>"),
    ]);

    /// <summary>A one-page PDF whose page draws a form that draws the next one, <paramref name="levels"/> forms deep (the engine reads 100).</summary>
    public static byte[] NestedFormsPdf(int levels) => RawPdf(
    [
        "<< /Type /Catalog /Pages 2 0 R >>",
        "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
        "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << /XObject << /X 5 0 R >> >> /Contents 4 0 R >>",
        "<< /Length 5 >>\nstream\n/X Do\nendstream",
        .. Enumerable.Range(0, levels).Select(i => i + 1 < levels
            ? string.Create(CultureInfo.InvariantCulture, $"<< /Type /XObject /Subtype /Form /BBox [0 0 200 200] /Resources << /XObject << /X {i + 6} 0 R >> >> /Length 5 >>\nstream\n/X Do\nendstream")
            : "<< /Type /XObject /Subtype /Form /BBox [0 0 9 9] /Length 3 >>\nstream\nq Q\nendstream"),
    ]);

    /// <summary>
    /// A one-page PDF that places every glyph by itself, as PDF producers do: the glyphs of a line in content-stream order from left to right (or,
    /// for a producer that writes right-to-left text in logical order, from right to left). A glyph is the text its code maps to (ToUnicode; a
    /// ligature glyph maps to several letters); a vowel mark has no width and is drawn <paramref name="markOffset"/> points into the glyph after it.
    /// The font is a Type 3 font without outlines: PdfPig ignores the ToUnicode map of a standard font.
    /// </summary>
    public static byte[] GlyphPdf(IReadOnlyList<IReadOnlyList<string>> lines, bool rightToLeft = false, double markOffset = 0)
    {
        var glyphs = lines.SelectMany(l => l).Distinct().ToList();
        string Code(string glyph) => (0x21 + glyphs.IndexOf(glyph)).ToString("X2", CultureInfo.InvariantCulture);
        static bool IsMark(string glyph) => glyph[0] == '\uFC60' || char.GetUnicodeCategory(glyph[0]) == UnicodeCategory.NonSpacingMark;

        var content = new StringBuilder();
        for (var i = 0; i < lines.Count; i++)
        {
            var x = rightToLeft ? 500.0 : 40.0;
            foreach (var glyph in lines[i])
            {
                var width = IsMark(glyph) ? 0 : 6;
                if (rightToLeft) x -= width;
                content.Append(CultureInfo.InvariantCulture, $"BT /F1 10 Tf 1 0 0 1 {x + (IsMark(glyph) ? markOffset : 0)} {800 - 20 * i} Tm <{Code(glyph)}> Tj ET\n");
                if (!rightToLeft) x += width;
            }
        }
        return GlyphPdfOf(glyphs, content);
    }

    /// <summary>
    /// A PDF like <see cref="GlyphPdf"/>, but placed as a word processor places a right-to-left line (for example Word): every space-separated
    /// word of <paramref name="lines"/> (given in reading order, left to right within a word) keeps its place on the page in that order, while
    /// its own glyphs are drawn left to right (the reverse of reading order, as a shaping engine advances its pen along one run). Unlike
    /// <see cref="GlyphPdf"/>, a line printed as a whole has every glyph of it in one visual run; this is the other real convention.
    /// </summary>
    public static byte[] WordOrderPdf(IReadOnlyList<string> lines)
    {
        var glyphs = lines.SelectMany(l => l.Split(' ')).SelectMany(w => w.Select(c => c.ToString())).Distinct().Append(" ").Distinct().ToList();
        string Code(string glyph) => (0x21 + glyphs.IndexOf(glyph)).ToString("X2", CultureInfo.InvariantCulture);

        var content = new StringBuilder();
        for (var i = 0; i < lines.Count; i++)
        {
            var wordStart = 500.0;
            var words = lines[i].Split(' ');
            for (var w = 0; w < words.Length; w++)
            {
                if (w > 0)
                {
                    content.Append(CultureInfo.InvariantCulture, $"BT /F1 10 Tf 1 0 0 1 {wordStart - 6} {800 - 20 * i} Tm <{Code(" ")}> Tj ET\n");
                    wordStart -= 6;
                }
                var x = wordStart - words[w].Length * 6;
                var rtl = words[w].Any(c => c is (>= '\u0590' and <= '\u08FF'));
                foreach (var glyph in rtl ? words[w].Reverse() : words[w])
                {
                    content.Append(CultureInfo.InvariantCulture, $"BT /F1 10 Tf 1 0 0 1 {x} {800 - 20 * i} Tm <{Code(glyph.ToString())}> Tj ET\n");
                    x += 6;
                }
                wordStart -= words[w].Length * 6;
            }
        }
        return GlyphPdfOf(glyphs, content);
    }

    /// <summary>The PDF of <see cref="GlyphPdf"/> and <see cref="WordOrderPdf"/>: a Type 3 font without outlines (PdfPig ignores the ToUnicode
    /// map of a standard font) whose <paramref name="content"/> stream places the glyphs of <paramref name="glyphs"/>.</summary>
    private static byte[] GlyphPdfOf(List<string> glyphs, StringBuilder content)
    {
        string Code(string glyph) => (0x21 + glyphs.IndexOf(glyph)).ToString("X2", CultureInfo.InvariantCulture);
        static bool IsMark(string glyph) => glyph[0] == '\uFC60' || char.GetUnicodeCategory(glyph[0]) == UnicodeCategory.NonSpacingMark;

        var map = new StringBuilder("/CIDInit /ProcSet findresource begin 12 dict begin begincmap /CMapName /Adobe-Identity-UCS def /CMapType 2 def\n")
            .Append(CultureInfo.InvariantCulture, $"1 begincodespacerange <00> <FF> endcodespacerange {glyphs.Count} beginbfchar\n");
        foreach (var glyph in glyphs)
            map.Append(CultureInfo.InvariantCulture, $"<{Code(glyph)}> <{string.Concat(glyph.Select(c => ((int)c).ToString("X4", CultureInfo.InvariantCulture)))}>\n");
        map.Append("endbfchar endcmap CMapName currentdict /CMap defineresource pop end end");

        var widths = string.Join(' ', glyphs.Select(g => IsMark(g) ? 0 : 600));
        var differences = string.Concat(glyphs.Select(_ => " /g"));
        return RawPdf(
        [
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << /Font << /F1 5 0 R >> >> /Contents 4 0 R >>",
            $"<< /Length {content.Length} >>\nstream\n{content}endstream",
            "<< /Type /Font /Subtype /Type3 /FontBBox [0 0 600 800] /FontMatrix [0.001 0 0 0.001 0 0] /CharProcs << /g 7 0 R >> " +
                $"/Encoding << /Type /Encoding /Differences [33{differences}] >> /FirstChar 33 /LastChar {32 + glyphs.Count} /Widths [{widths}] /ToUnicode 6 0 R >>",
            $"<< /Length {map.Length} >>\nstream\n{map}\nendstream",
            "<< /Length 9 >>\nstream\n600 0 d0\nendstream",
        ]);
    }

    /// <summary>A Word file: blocks are headings ("# Title", "## Sub"), paragraphs, or tables ("|a|b|" rows separated by '\n').</summary>
    public static byte[] Docx(IReadOnlyList<string> blocks, string? title = null)
    {
        using var stream = new MemoryStream();
        using (var document = WordprocessingDocument.Create(stream, WordprocessingDocumentType.Document))
        {
            if (title is not null) document.PackageProperties.Title = title;
            var main = document.AddMainDocumentPart();
            var styles = main.AddNewPart<StyleDefinitionsPart>();
            // Style ids as a localized Word writes them; the names are what identifies headings.
            styles.Styles = new W.Styles(
                new W.Style(new W.StyleName { Val = "heading 1" }) { Type = W.StyleValues.Paragraph, StyleId = "Ueberschrift1" },
                new W.Style(new W.StyleName { Val = "heading 2" }) { Type = W.StyleValues.Paragraph, StyleId = "Ueberschrift2" });
            var body = new W.Body();
            foreach (var block in blocks)
            {
                if (block.StartsWith('|'))
                {
                    var table = new W.Table();
                    foreach (var row in block.Split('\n'))
                        table.Append(new W.TableRow(row.Trim('|').Split('|').Select(cell => new W.TableCell(new W.Paragraph(new W.Run(new W.Text(cell.Trim())))))));
                    body.Append(table);
                }
                else if (block.StartsWith('#'))
                {
                    var level = block.TakeWhile(c => c == '#').Count();
                    body.Append(new W.Paragraph(new W.ParagraphProperties(new W.ParagraphStyleId { Val = "Ueberschrift" + level }),
                        new W.Run(new W.Text(block[level..].Trim()))));
                }
                else body.Append(new W.Paragraph(new W.Run(new W.Text(block) { Space = SpaceProcessingModeValues.Preserve })));
            }
            main.Document = new W.Document(body);
        }
        return stream.ToArray();
    }

    /// <summary>A PowerPoint file with one slide per (title, body lines, notes).</summary>
    public static byte[] Pptx(IReadOnlyList<(string Title, string Body, string? Notes)> slides)
    {
        using var stream = new MemoryStream();
        using (var document = PresentationDocument.Create(stream, PresentationDocumentType.Presentation))
        {
            var presentation = document.AddPresentationPart();
            var ids = new P.SlideIdList();
            uint id = 256;
            var number = 0;
            foreach (var (title, text, notes) in slides)
            {
                var slidePart = presentation.AddNewPart<SlidePart>("rId" + (++number).ToString(CultureInfo.InvariantCulture));
                slidePart.Slide = new P.Slide(new P.CommonSlideData(new P.ShapeTree(
                    new P.NonVisualGroupShapeProperties(new P.NonVisualDrawingProperties { Id = 1, Name = "" }, new P.NonVisualGroupShapeDrawingProperties(),
                        new P.ApplicationNonVisualDrawingProperties()),
                    new P.GroupShapeProperties(),
                    Shape(2, "Title", P.PlaceholderValues.Title, [title]),
                    Shape(3, "Content", P.PlaceholderValues.Body, text.Split('\n')))));
                if (notes is not null)
                {
                    var notesPart = slidePart.AddNewPart<NotesSlidePart>();
                    notesPart.NotesSlide = new P.NotesSlide(new P.CommonSlideData(new P.ShapeTree(
                        new P.NonVisualGroupShapeProperties(new P.NonVisualDrawingProperties { Id = 1, Name = "" }, new P.NonVisualGroupShapeDrawingProperties(),
                            new P.ApplicationNonVisualDrawingProperties()),
                        new P.GroupShapeProperties(),
                        Shape(2, "Notes", P.PlaceholderValues.Body, [notes]))));
                }
                ids.Append(new P.SlideId { Id = id++, RelationshipId = "rId" + number.ToString(CultureInfo.InvariantCulture) });
            }
            presentation.Presentation = new P.Presentation(ids);
        }
        return stream.ToArray();

        static P.Shape Shape(uint id, string name, P.PlaceholderValues type, IEnumerable<string> paragraphs) => new(
            new P.NonVisualShapeProperties(new P.NonVisualDrawingProperties { Id = id, Name = name }, new P.NonVisualShapeDrawingProperties(),
                new P.ApplicationNonVisualDrawingProperties(new P.PlaceholderShape { Type = type })),
            new P.ShapeProperties(),
            new P.TextBody([new A.BodyProperties(), new A.ListStyle(), .. paragraphs.Select(p => new A.Paragraph(new A.Run(new A.Text(p))))]));
    }

    /// <summary>An Excel file with sheets of rows (shared strings for text, numbers as values).</summary>
    public static byte[] Xlsx(IReadOnlyList<(string Name, IReadOnlyList<object[]> Rows)> sheets)
    {
        using var stream = new MemoryStream();
        using (var document = SpreadsheetDocument.Create(stream, SpreadsheetDocumentType.Workbook))
        {
            var workbook = document.AddWorkbookPart();
            var strings = new List<string>();
            var sheetList = new S.Sheets();
            uint sheetId = 1;
            foreach (var (name, rows) in sheets)
            {
                var worksheet = workbook.AddNewPart<WorksheetPart>();
                var data = new S.SheetData();
                foreach (var row in rows)
                {
                    var cells = row.Select(value => value is string text
                        ? new S.Cell { DataType = S.CellValues.SharedString, CellValue = new S.CellValue(Index(strings, text).ToString(CultureInfo.InvariantCulture)) }
                        : new S.Cell { CellValue = new S.CellValue(Convert.ToString(value, CultureInfo.InvariantCulture)!) });
                    data.Append(new S.Row(cells));
                }
                worksheet.Worksheet = new S.Worksheet(data);
                sheetList.Append(new S.Sheet { Name = name, SheetId = sheetId++, Id = workbook.GetIdOfPart(worksheet) });
            }
            var shared = workbook.AddNewPart<SharedStringTablePart>();
            shared.SharedStringTable = new S.SharedStringTable(strings.Select(s => new S.SharedStringItem(new S.Text(s))));
            workbook.Workbook = new S.Workbook(sheetList);
        }
        return stream.ToArray();

        static int Index(List<string> strings, string text)
        {
            var index = strings.IndexOf(text);
            if (index >= 0) return index;
            strings.Add(text);
            return strings.Count - 1;
        }
    }

    /// <summary>
    /// A Word file with the parts readers treat differently: a footnote, a comment, a content control, a nested table, a tracked deletion and
    /// right-to-left paragraphs.
    /// </summary>
    public static byte[] RichDocx()
    {
        using var stream = new MemoryStream();
        using (var document = WordprocessingDocument.Create(stream, WordprocessingDocumentType.Document))
        {
            var main = document.AddMainDocumentPart();
            main.AddNewPart<StyleDefinitionsPart>().Styles = new W.Styles(
                new W.Style(new W.StyleName { Val = "heading 1" }) { Type = W.StyleValues.Paragraph, StyleId = "Heading1" });
            main.AddNewPart<FootnotesPart>().Footnotes = new W.Footnotes(
                new W.Footnote(new W.Paragraph(new W.Run(new W.SeparatorMark()))) { Type = W.FootnoteEndnoteValues.Separator, Id = -1 },
                new W.Footnote(Paragraph("Valid until the end of 2027 (zqxfootnote).")) { Id = 1 });
            main.AddNewPart<WordprocessingCommentsPart>().Comments = new W.Comments(
                new W.Comment(Paragraph("Please check this number.")) { Id = "0", Author = "Reviewer" });
            var heading = Paragraph("Contract");
            heading.PrependChild(new W.ParagraphProperties(new W.ParagraphStyleId { Val = "Heading1" }));
            var noted = Paragraph("The price is 100.");
            noted.Append(new W.Run(new W.FootnoteReference { Id = 1 }), new W.Run(new W.CommentReference { Id = "0" }),
                new W.DeletedRun(new W.Run(new W.DeletedText("The price was 90."))) { Id = "9", Author = "Reviewer" });
            main.Document = new W.Document(new W.Body(heading, noted,
                new W.SdtBlock(new W.SdtContentBlock(Paragraph("Text of a content control."))),
                new W.Table(
                    new W.TableRow(new W.TableCell(Paragraph("Item")), new W.TableCell(Paragraph("Details"))),
                    new W.TableRow(new W.TableCell(Paragraph("Server")), new W.TableCell(
                        new W.Table(new W.TableRow(new W.TableCell(Paragraph("64 GB")))), Paragraph("rack")))),
                RightToLeft("يحفظ الخادم السجل اليومي."), RightToLeft("השרת שומר את היומן.")));
        }
        return stream.ToArray();

        static W.Paragraph Paragraph(string text) => new(new W.Run(new W.Text(text)));
        static W.Paragraph RightToLeft(string text) =>
            new(new W.ParagraphProperties(new W.BiDi()), new W.Run(new W.RunProperties(new W.RightToLeftText()), new W.Text(text)));
    }

    /// <summary>
    /// A Word file whose content controls are <paramref name="levels"/> deep. Readers that load elements with recursion can end their stack on it;
    /// the engine's reader refuses more than 256 levels of XML.
    /// </summary>
    public static byte[] NestedDocx(int levels)
    {
        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            Write("[Content_Types].xml", "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">" +
                "<Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/><Override PartName=\"/word/document.xml\" " +
                "ContentType=\"application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml\"/></Types>");
            Write("_rels/.rels", "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" " +
                "Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument\" Target=\"word/document.xml\"/></Relationships>");
            Write("word/document.xml", "<w:document xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\"><w:body>" +
                string.Concat(Enumerable.Repeat("<w:sdt><w:sdtContent>", levels)) + "<w:p><w:r><w:t>Deep</w:t></w:r></w:p>" +
                string.Concat(Enumerable.Repeat("</w:sdtContent></w:sdt>", levels)) + "</w:body></w:document>");

            void Write(string name, string xml)
            {
                using var content = zip.CreateEntry(name, CompressionLevel.NoCompression).Open();
                content.Write(Encoding.UTF8.GetBytes(xml));
            }
        }
        return stream.ToArray();
    }

    /// <summary>The Excel file with its sheet number <paramref name="sheet"/> (1-based) hidden.</summary>
    public static byte[] HideSheet(byte[] xlsx, int sheet)
    {
        using var stream = new MemoryStream();
        stream.Write(xlsx);
        using (var document = SpreadsheetDocument.Open(stream, true))
            document.WorkbookPart!.Workbook!.Sheets!.Elements<S.Sheet>().ElementAt(sheet - 1).State = S.SheetStateValues.Hidden;
        return stream.ToArray();
    }

    /// <summary>The PowerPoint file with a table (rows of cells) added to its first slide.</summary>
    public static byte[] AddSlideTable(byte[] pptx, IReadOnlyList<string[]> rows)
    {
        using var stream = new MemoryStream();
        stream.Write(pptx);
        using (var document = PresentationDocument.Open(stream, true))
        {
            var presentation = document.PresentationPart!;
            var first = presentation.Presentation!.SlideIdList!.Elements<P.SlideId>().First().RelationshipId!.Value!;
            var table = new A.Table(new A.TableProperties(), new A.TableGrid());
            foreach (var row in rows)
                table.Append(new A.TableRow(row.Select(cell => new A.TableCell(
                    new A.TextBody(new A.BodyProperties(), new A.Paragraph(new A.Run(new A.Text(cell)))), new A.TableCellProperties()))) { Height = 1 });
            ((SlidePart)presentation.GetPartById(first)).Slide!.CommonSlideData!.ShapeTree!.Append(new P.GraphicFrame(
                new P.NonVisualGraphicFrameProperties(new P.NonVisualDrawingProperties { Id = 9, Name = "Table" }, new P.NonVisualGraphicFrameDrawingProperties(),
                    new P.ApplicationNonVisualDrawingProperties()),
                new P.Transform(), new A.Graphic(new A.GraphicData(table) { Uri = "http://schemas.openxmlformats.org/drawingml/2006/table" })));
        }
        return stream.ToArray();
    }

    /// <summary>A valid PNG of one colour.</summary>
    public static byte[] Png(int width, int height)
    {
        using var output = new MemoryStream();
        output.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        var header = new byte[13];
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(header, width);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), height);
        header[8] = 8; // bit depth
        header[9] = 2; // RGB
        Chunk(output, "IHDR", header);
        using var raw = new MemoryStream();
        using (var zlib = new ZLibStream(raw, CompressionLevel.Fastest, leaveOpen: true))
        {
            var row = new byte[1 + width * 3];
            for (var x = 0; x < width; x++) { row[1 + x * 3] = 0x30; row[2 + x * 3] = 0x80; row[3 + x * 3] = 0xC0; }
            for (var y = 0; y < height; y++) zlib.Write(row);
        }
        Chunk(output, "IDAT", raw.ToArray());
        Chunk(output, "IEND", []);
        return output.ToArray();

        static void Chunk(Stream output, string type, byte[] data)
        {
            var length = new byte[4];
            System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(length, data.Length);
            output.Write(length);
            var typed = Encoding.ASCII.GetBytes(type).Concat(data).ToArray();
            output.Write(typed);
            var crc = new byte[4];
            System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(crc, Crc32(typed));
            output.Write(crc);
        }
    }

    /// <summary>The start of a baseline JPEG with its frame header (SOF0) of the given size.</summary>
    public static byte[] JpegHeader(int width, int height) =>
    [
        0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, (byte)'J', (byte)'F', (byte)'I', (byte)'F', 0, 1, 1, 0, 0, 1, 0, 1, 0, 0,
        0xFF, 0xC0, 0x00, 0x11, 0x08, (byte)(height >> 8), (byte)height, (byte)(width >> 8), (byte)width, 3, 1, 0x22, 0, 2, 0x11, 1, 3, 0x11, 1,
        0xFF, 0xD9,
    ];

    public static byte[] GifHeader(int width, int height) =>
        [.. "GIF89a"u8.ToArray(), (byte)width, (byte)(width >> 8), (byte)height, (byte)(height >> 8), 0, 0, 0, (byte)';'];

    /// <summary>A ZIP named like an Office file whose single entry inflates to <paramref name="bytes"/> bytes of one character (a zip bomb).</summary>
    public static byte[] ZipBomb(long bytes)
    {
        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            var entry = zip.CreateEntry("word/document.xml", CompressionLevel.SmallestSize);
            using var content = entry.Open();
            var block = new byte[1 << 20];
            Array.Fill(block, (byte)'a');
            for (long written = 0; written < bytes; written += block.Length) content.Write(block, 0, (int)Math.Min(block.Length, bytes - written));
        }
        return stream.ToArray();
    }

    private static uint Crc32(byte[] data)
    {
        var crc = 0xFFFFFFFFu;
        foreach (var b in data)
        {
            crc ^= b;
            for (var k = 0; k < 8; k++) crc = (crc & 1) != 0 ? 0xEDB88320u ^ (crc >> 1) : crc >> 1;
        }
        return crc ^ 0xFFFFFFFFu;
    }
}
