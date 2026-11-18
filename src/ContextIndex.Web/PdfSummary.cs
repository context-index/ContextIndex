using System.Text;
namespace ContextIndex.Web;

/// <summary>
/// Minimal offline PDF summary without external rendering dependencies.
/// Restricted to ASCII Helvetica; internationalized typesetting requires a proper font-based PDF renderer.
/// </summary>
public static class PdfSummary
{
    public static byte[] Create(string heading, IEnumerable<string> rows)
    {
        var lines = new[] { heading, "ContextIndex knowledge index report", "Generated: " + DateTimeOffset.UtcNow.ToString("u") }
            .Concat(rows).Take(40).ToArray();
        static string Literal(string text)
        {
            var ascii = new string(text.Select(c => c is >= ' ' and <= '~' ? c : '?').ToArray());
            return ascii.Replace("\\", "\\\\").Replace("(", "\\(").Replace(")", "\\)");
        }
        var content = new StringBuilder("BT /F1 11 Tf 50 790 Td 16 TL\n");
        foreach (var line in lines) content.Append('(').Append(Literal(line[..Math.Min(line.Length, 105)])).Append(") Tj T*\n");
        content.Append("ET\n");
        var commands = Encoding.ASCII.GetBytes(content.ToString());
        using var output = new MemoryStream();
        void Write(string text) { var bytes=Encoding.ASCII.GetBytes(text); output.Write(bytes); }
        Write("%PDF-1.4\n");
        var offsets = new List<long> { 0 };
        void Object(int id, string body) { offsets.Add(output.Position); Write($"{id} 0 obj\n{body}\nendobj\n"); }
        Object(1,"<< /Type /Catalog /Pages 2 0 R >>");
        Object(2,"<< /Type /Pages /Kids [3 0 R] /Count 1 >>");
        Object(3,"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Contents 4 0 R /Resources << /Font << /F1 5 0 R >> >> >>");
        offsets.Add(output.Position);
        Write($"4 0 obj\n<< /Length {commands.Length} >>\nstream\n");
        output.Write(commands); Write("endstream\nendobj\n");
        Object(5,"<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>");
        var xref = output.Position;
        Write("xref\n0 6\n0000000000 65535 f \n");
        for(var i=1;i<=5;i++)Write($"{offsets[i]:D10} 00000 n \n");
        Write($"trailer\n<< /Size 6 /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        return output.ToArray();
    }
}
