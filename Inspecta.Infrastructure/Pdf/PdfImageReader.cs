using Inspecta.Application.Interfaces;
using QuestPDF.Infrastructure;

namespace Inspecta.Infrastructure.Pdf;

/// <summary>Asks the PDF engine to open a picture: what it cannot open it cannot print.</summary>
public sealed class PdfImageReader : IImageReader
{
    public bool CanRead(byte[] image)
    {
        try
        {
            Image.FromBinaryData(image).Dispose();
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }
}
