using System.Printing;
using Cadra.Core;
using Cadra.Output;

namespace Cadra;

public static class PrinterGeometry
{
    private const double MmPerDip = 25.4 / 96;

    public static PrintMedia Media(PrintQueue queue, PrintTicket ticket, Paper fallback)
    {
        var caps = queue.GetPrintCapabilities(ticket);
        var width = caps.OrientedPageMediaWidth;
        var height = caps.OrientedPageMediaHeight;
        if (!(width > 0 && height > 0))
        {
            width = ticket.PageMediaSize?.Width;
            height = ticket.PageMediaSize?.Height;
            if (ticket.PageOrientation is PageOrientation.Landscape or PageOrientation.ReverseLandscape)
                (width, height) = (height, width);
        }
        var paper = width > 0 && height > 0 ? new Paper(ticket.PageMediaSize?.PageMediaSizeName?.ToString() ?? fallback.Name,
            width.Value * MmPerDip, height.Value * MmPerDip) : fallback;
        var reference = PrintMedia.Reference(paper, queue.FullName.Contains("DeskJet 37", StringComparison.OrdinalIgnoreCase));
        var area = caps.PageImageableArea;
        if (area is null || width is null || height is null || area.ExtentWidth <= 0 || area.ExtentHeight <= 0 ||
            area.OriginWidth < 0 || area.OriginHeight < 0 || area.OriginWidth + area.ExtentWidth > width.Value + 1 ||
            area.OriginHeight + area.ExtentHeight > height.Value + 1) return reference;
        var margins = new Insets(area.OriginWidth * MmPerDip, area.OriginHeight * MmPerDip,
            Math.Max(0, width.Value - area.OriginWidth - area.ExtentWidth) * MmPerDip,
            Math.Max(0, height.Value - area.OriginHeight - area.ExtentHeight) * MmPerDip);
        return new(paper, margins, true);
    }

    public static Insets Margins(PrintQueue queue, PrintTicket ticket, Paper paper)
    {
        var media = Media(queue, ticket, paper);
        if (!media.DriverMeasured || Math.Abs(media.Paper.Width - paper.Width) > 1 || Math.Abs(media.Paper.Height - paper.Height) > 1)
            throw new InvalidOperationException("Le pilote ne confirme pas la zone imprimable pour ce format et cette orientation.");
        return media.Margins;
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
        var caps = queue.GetPrintCapabilities(prior);
        var available = caps.PageMediaSizeCapability
            .Where(s => s.Width.HasValue && s.Height.HasValue)
            .Select(s => (Size: s, Error: Math.Abs(s.Width!.Value / dip - w) + Math.Abs(s.Height!.Value / dip - h)))
            .Where(s => s.Error <= .6).OrderBy(s => s.Error).FirstOrDefault().Size;
        if (available is null && name == "10 × 15 cm")
            available = caps.PageMediaSizeCapability.FirstOrDefault(s => s.PageMediaSizeName == PageMediaSizeName.NorthAmerica4x6);
        var requested = new PrintTicket { PageMediaSize = available ?? size,
            PageOrientation = landscape ? PageOrientation.Landscape : PageOrientation.Portrait };
        ExactTicket(requested, caps, queue);
        return queue.MergeAndValidatePrintTicket(prior, requested).ValidatedPrintTicket;
    }

    public static void ExactTicket(PrintTicket ticket, PrintCapabilities caps, PrintQueue queue)
    {
        if (caps.PagesPerSheetCapability.Contains(1)) ticket.PagesPerSheet = 1;
        if (caps.PageScalingFactorRange is { MinimumScale: <= 100, MaximumScale: >= 100 }) ticket.PageScalingFactor = 100;
        if (queue.FullName.Contains("DeskJet 37", StringComparison.OrdinalIgnoreCase) && caps.PageBorderlessCapability.Contains(PageBorderless.None))
            ticket.PageBorderless = PageBorderless.None;
    }
}
