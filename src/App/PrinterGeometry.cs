using System.Printing;
using Cadra.Core;

namespace Cadra;

public static class PrinterGeometry
{
    public static Insets Margins(PrintQueue queue, PrintTicket ticket, Paper paper)
    {
        var caps = queue.GetPrintCapabilities(ticket);
        var area = caps.PageImageableArea;
        var width = caps.OrientedPageMediaWidth;
        var height = caps.OrientedPageMediaHeight;
        const double mm = 25.4 / 96;
        if (area is null || width is null || height is null ||
            Math.Abs(width.Value * mm - paper.Width) > 1 || Math.Abs(height.Value * mm - paper.Height) > 1)
            throw new InvalidOperationException("Le pilote ne confirme pas la zone imprimable pour ce format et cette orientation.");
        return new(Math.Max(0, area.OriginWidth * mm), Math.Max(0, area.OriginHeight * mm),
            Math.Max(0, (width.Value - area.OriginWidth - area.ExtentWidth) * mm),
            Math.Max(0, (height.Value - area.OriginHeight - area.ExtentHeight) * mm));
    }

    public static PrintTicket ForPaper(PrintQueue queue, Paper paper)
    {
        var prior = queue.UserPrintTicket ?? queue.DefaultPrintTicket;
        var landscape = paper.Width > paper.Height;
        var w = Math.Min(paper.Width, paper.Height);
        var h = Math.Max(paper.Width, paper.Height);
        const double dip = 96 / 25.4;
        var name = Paper.Presets.FirstOrDefault(p => Math.Abs(p.Width - w) < .01 && Math.Abs(p.Height - h) < .01)?.Name;
        var size = name switch
        {
            "A3" => new PageMediaSize(PageMediaSizeName.ISOA3),
            "A4" => new PageMediaSize(PageMediaSizeName.ISOA4),
            "A5" => new PageMediaSize(PageMediaSizeName.ISOA5),
            "A6" => new PageMediaSize(PageMediaSizeName.ISOA6),
            _ => new PageMediaSize(w * dip, h * dip)
        };
        var requested = new PrintTicket { PageMediaSize = size,
            PageOrientation = landscape ? PageOrientation.Landscape : PageOrientation.Portrait };
        return queue.MergeAndValidatePrintTicket(prior, requested).ValidatedPrintTicket;
    }
}
