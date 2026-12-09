using System.Drawing.Imaging;
using System.IO;
using System.Text;
using PdfiumViewer;
using PdfiumViewer.Core;
using PdfiumViewer.Enums;

namespace Floaty.Tests;

public sealed class PdfiumTests
{
    [Fact]
    public void PdfiumLoadsTextAndRendersPage()
    {
        using var stream = new MemoryStream(CreatePdf("Floaty test document"));
        using var document = PdfDocument.Load(stream);

        Assert.Equal(1, document.PageCount);
        Assert.Contains("Floaty test document", document.Pages[0].GetText());

        using var rendered = document.Pages[0].Render(
            300,
            400,
            96,
            96,
            PdfRotation.Rotate0,
            PdfRenderFlags.None);
        using var imageStream = new MemoryStream();
        rendered.Save(imageStream, ImageFormat.Png);
        Assert.True(imageStream.Length > 0);
    }

    private static byte[] CreatePdf(string text)
    {
        var contentStream = $"BT /F1 18 Tf 72 720 Td ({text}) Tj ET\n";
        var objects = new[]
        {
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << /Font << /F1 4 0 R >> >> /Contents 5 0 R >>",
            "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>",
            $"<< /Length {Encoding.ASCII.GetByteCount(contentStream)} >>\nstream\n{contentStream}endstream"
        };

        var pdf = new StringBuilder("%PDF-1.4\n");
        var offsets = new List<int> { 0 };
        foreach (var (body, index) in objects.Select((body, index) => (body, index)))
        {
            offsets.Add(Encoding.ASCII.GetByteCount(pdf.ToString()));
            pdf.Append($"{index + 1} 0 obj\n{body}\nendobj\n");
        }

        var xrefOffset = Encoding.ASCII.GetByteCount(pdf.ToString());
        pdf.Append($"xref\n0 {objects.Length + 1}\n0000000000 65535 f \n");
        foreach (var offset in offsets.Skip(1))
            pdf.Append($"{offset:D10} 00000 n \n");
        pdf.Append($"trailer\n<< /Size {objects.Length + 1} /Root 1 0 R >>\nstartxref\n{xrefOffset}\n%%EOF\n");
        return Encoding.ASCII.GetBytes(pdf.ToString());
    }
}
