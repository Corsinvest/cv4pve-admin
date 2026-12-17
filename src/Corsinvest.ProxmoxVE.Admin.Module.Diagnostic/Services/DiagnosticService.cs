/*
 * SPDX-FileCopyrightText: Copyright Corsinvest Srl
 * SPDX-License-Identifier: AGPL-3.0-only
 */
using Corsinvest.ProxmoxVE.Admin.Core;
using Corsinvest.ProxmoxVE.Admin.Core.Exporters.Excel;
using Corsinvest.ProxmoxVE.Admin.Core.Helpers;
using Corsinvest.ProxmoxVE.Diagnostic.Api;
using MigraDoc.DocumentObjectModel;
using MigraDoc.DocumentObjectModel.Tables;
using MigraDoc.Rendering;
using MigraDocColors = MigraDoc.DocumentObjectModel.Colors;

namespace Corsinvest.ProxmoxVE.Admin.Module.Diagnostic.Services;

public class DiagnosticService(IStringLocalizer<DiagnosticService> L, ISettingsService settingsService) : IDiagnosticService
{
    protected IStringLocalizer L { get; } = L;
    protected ISettingsService SettingsService { get; } = settingsService;

    public virtual string GetHelpUrl(JobDetail jobDetail)
    {
        var url = string.Empty;
        switch (jobDetail.Context)
        {
            case DiagnosticResultContext.Node:
                switch (jobDetail.SubContext)
                {
                    case "EOL": url = "https://pve.proxmox.com/wiki/FAQ"; break;
                    default: break;
                }
                break;

            case DiagnosticResultContext.Cluster: break;
            case DiagnosticResultContext.Storage: break;

            case DiagnosticResultContext.Qemu:
                switch (jobDetail.SubContext)
                {
                    case "Agent": url = "https://pve.proxmox.com/wiki/Qemu-guest-agent"; break;

                    case "OSNotMaintained":
                        if (jobDetail.Description.Contains("Windows"))
                        {
                            url = "https://endoflife.date/windows";
                        }
                        else if (jobDetail.Description.Contains("Linux"))
                        {
                            url = "https://endoflife.date/linux";
                        }
                        break;

                    case "VirtIO":
                        if (jobDetail.Description.Contains("network"))
                        {
                            url = "https://pve.proxmox.com/pve-docs/chapter-qm.html#qm_network_device";
                        }
                        break;

                    case "StartOnBoot":
                        url = "https://pve.proxmox.com/pve-docs/pve-admin-guide.html#qm_startup_and_shutdown";
                        break;

                    default: break;
                }
                break;

            case DiagnosticResultContext.Lxc: break;

            default: break;
        }

        return url;
    }

    public string? GetPveResourceUrl(string idResource, DiagnosticResultContext context, string clusterName)
    {
        if (string.IsNullOrEmpty(idResource)) { return null; }

        var data = idResource.Split("/");

        // Null, not "#", for everything else: storage, users and cluster-wide settings have no
        // page here, and "#" is a link that navigates away and loses the report.
        return context switch
        {
            DiagnosticResultContext.Node when data.Length > 1 => UrlHelper.Resources.NodeUrl(data[1], clusterName),
            DiagnosticResultContext.Qemu or DiagnosticResultContext.Lxc when data.Length > 3 && long.TryParse(data[3], out var vmid) => UrlHelper.Resources.VmUrl(vmid, clusterName),
            _ => null,
        };
    }

    public string GetResourceLabel(string idResource, DiagnosticResultContext context, string clusterName)
    {
        if (string.IsNullOrEmpty(idResource)) { return $"{context} ({clusterName})"; }

        var parts = idResource.Split('/');

        return context switch
        {
            DiagnosticResultContext.Node when parts.Length > 1
                => $"Node {parts[1]} ({clusterName})",

            DiagnosticResultContext.Qemu when parts.Length > 3
                => $"VM {parts[3]} on {parts[1]} ({clusterName})",

            DiagnosticResultContext.Lxc when parts.Length > 3
                => $"CT {parts[3]} on {parts[1]} ({clusterName})",

            DiagnosticResultContext.Storage when parts.Length > 1
                => $"Storage {parts[^1]} ({clusterName})",

            DiagnosticResultContext.Cluster
                => $"Cluster {clusterName}: {idResource}",

            _ => $"{context}: {idResource} ({clusterName})"
        };
    }

    public Stream GenerateReport(JobResult result, ReportFormat format)
        => format switch
        {
            ReportFormat.Pdf => GeneratePdf(result),
            ReportFormat.Excel => GenerateExcel(result),
            _ => throw new ArgumentOutOfRangeException(nameof(format), format, null),
        };

    protected virtual MemoryStream GeneratePdf(JobResult result)
    {
        _pdfContents.Clear();

        var document = new Document();

        // The cover section is created first so it renders as page 1, but it is filled
        // last: the table of contents needs the headings registered by the body sections.
        var cover = CreateSection(document);
        var section = CreateSection(document);

        AddExecutiveSummary(section, result);
        AddIssuesSection(section, result);
        AddComplianceSections(section, result);
        AddFooter(section);

        AddCoverPage(cover, result);
        AddFooter(cover);

        return Render(document);
    }

    private readonly List<(string Title, string Description, string Bookmark)> _pdfContents = [];

    /// <summary>
    /// Adds a bookmarked heading (also shown in the PDF outline) and registers it in the
    /// cover page table of contents. Use it for every top-level block of the PDF body.
    /// </summary>
    protected Paragraph AddSectionHeading(Section section, string title, string description)
        => AddSectionHeading(section, title, description, 14);

    /// <inheritdoc cref="AddSectionHeading(Section, string, string)"/>
    protected Paragraph AddSectionHeading(Section section, string title, string description, int fontSize)
    {
        var bookmark = $"section{_pdfContents.Count + 1}";
        _pdfContents.Add((title, description, bookmark));

        var heading = section.AddParagraph();
        heading.AddBookmark(bookmark);
        heading.AddFormattedText(title, TextFormat.Bold);
        heading.Format.Font.Size = fontSize;
        heading.Format.OutlineLevel = OutlineLevel.Level1;
        heading.Format.KeepWithNext = true;
        heading.Format.SpaceAfter = Unit.FromMillimeter(5);
        return heading;
    }

    private void AddCoverPage(Section cover, JobResult result)
    {
        var appSettings = SettingsService.GetAppSettings();
        var width = Unit.FromCentimeter(19);

        var title = cover.AddParagraph();
        title.AddFormattedText(L["Diagnostic result of cluster '{0}' Date {1}", result.ClusterName, result.Start], TextFormat.Bold);
        title.Format.Font.Size = 20;
        title.Format.SpaceAfter = Unit.FromMillimeter(10);

        AddCoverHeading(cover, L["Report Information"]);

        var info = cover.AddTable();
        info.Borders.Visible = false;
        info.Format.Font.Size = 10;
        info.AddColumn(width * 0.25);
        info.AddColumn(width * 0.75);

        foreach (var (label, value) in new[]
        {
            (L["Cluster"].Value, result.ClusterName),
            (L["Generated"].Value, DateTime.Now.ToString("g")),
            (L["Application"].Value, $"{appSettings.AppName} v{BuildInfo.Version}"),
        })
        {
            var row = info.AddRow();
            row.Cells[0].AddParagraph(label + ":");
            row.Cells[1].AddParagraph(value);
        }

        cover.AddParagraph().Format.SpaceAfter = Unit.FromMillimeter(5);
        AddCoverHeading(cover, L["Contents"]);

        var contents = cover.AddTable();
        contents.Borders.Visible = false;
        contents.Format.Font.Size = 10;
        contents.AddColumn(width * 0.30);
        contents.AddColumn(width * 0.60);
        contents.AddColumn(width * 0.10);

        foreach (var (text, description, bookmark) in _pdfContents)
        {
            var row = contents.AddRow();
            row.TopPadding = 2;

            var link = row.Cells[0].AddParagraph().AddHyperlink(bookmark);
            link.AddText(text);
            link.Font.Color = MigraDocColors.Blue;
            link.Font.Underline = Underline.Single;

            row.Cells[1].AddParagraph(description);

            var pageCell = row.Cells[2].AddParagraph();
            pageCell.Format.Alignment = ParagraphAlignment.Right;
            pageCell.AddHyperlink(bookmark).AddPageRefField(bookmark);
        }
    }

    private static void AddCoverHeading(Section cover, string text)
    {
        var heading = cover.AddParagraph(text);
        heading.Format.Font.Size = 14;
        heading.Format.Font.Bold = true;
        heading.Format.SpaceAfter = Unit.FromMillimeter(3);
    }

    /// <summary>
    /// Hook for the Executive Summary block printed right after the title.
    /// CE base prints nothing; EE renders the gravity counters and the top critical issues.
    /// </summary>
    protected virtual void AddExecutiveSummary(Section section, JobResult result) { }

    protected virtual Stream GenerateExcel(JobResult result)
    {
        var builder = new ExcelBuilder(SettingsService.GetAppSettings());

        AddIssuesSheet(builder, result);
        if (result.ResolvedDetails.Count != 0)
        {
            builder.AddSheet("Resolved Issues", L["Issues of the previous scan no longer found"], ToExcelRows(result.ResolvedDetails));
        }
        AddIgnoredIssuesSheet(builder, result);
        AddComplianceSheets(builder, result);

        return builder.Build(L["Diagnostic result of cluster '{0}' Date {1}", result.ClusterName, result.Start]);
    }

    /// <summary>
    /// CE base renders a single "Compliance" page that points the user to the Enterprise Edition.
    /// EE overrides this and renders one full page per supported standard, reusing
    /// <see cref="AddComplianceHeader"/> for the per-page boilerplate (page break + title + disclaimer).
    /// </summary>
    protected virtual void AddComplianceSections(Section section, JobResult result)
    {
        AddComplianceHeader(section, L["Compliance"], L["Compliance mapping is available in the Enterprise Edition"]);
        SubscriptionGateReportHelper.AddEnterprisePlaceholder(
            section,
            L["Compliance mapping (ISO 27001, ISO 27017, ISO 27018, ISO 22301, NIS2, NIS2 Implementing Regulation, DORA, GDPR, PCI DSS, NIST CSF, NIST SP 800-53, CIS Controls, SOC 2, AgID, ACN, ENS, BSI C5, BSI IT-Grundschutz) is available in the Enterprise Edition."],
            L["Get Enterprise"]);
    }

    /// <summary>
    /// Inserts a page break, a section title and the compact compliance disclaimer.
    /// Shared between CE (one Compliance page) and EE (one page per standard) so that
    /// every page extracted in isolation still carries the audit-scope notice.
    /// </summary>
    protected void AddComplianceHeader(Section section, string title, string description)
    {
        section.AddPageBreak();

        var titleParagraph = AddSectionHeading(section, title, description);
        titleParagraph.Format.SpaceAfter = Unit.FromMillimeter(2);

        var disclaimer = section.AddParagraph(ComplianceDisclaimerText());
        disclaimer.Format.Font.Size = 7;
        disclaimer.Format.Font.Italic = true;
        disclaimer.Format.Font.Color = MigraDocColors.DarkGray;
        disclaimer.Format.SpaceAfter = Unit.FromMillimeter(3);
    }

    /// <summary>
    /// The disclaimer text that appears above every compliance section in PDF and on
    /// every compliance sheet in Excel. Kept here in CE base so both editions stay in sync.
    /// </summary>
    protected string ComplianceDisclaimerText()
        => L["The compliance mapping is automated and technical only — it covers the subset of each standard that can be verified from the Proxmox VE state. Policies, training, supplier management, physical security and other organisational controls are out of scope. A passing check confirms only that the specific automated rule passed; full conformity usually requires manual evidence (policies, procedures, evidence of operation). This report does not constitute a formal audit or certification."];

    /// <summary>
    /// CE base adds a single placeholder sheet. EE overrides it and adds one sheet per standard.
    /// </summary>
    protected virtual void AddComplianceSheets(ExcelBuilder builder, JobResult result)
        => builder.AddSheet(L["Compliance"],
                            L["Compliance mapping is available in the Enterprise Edition"],
                            sheet =>
                            {
                                sheet.AddNote(L["Disclaimer"], ComplianceDisclaimerText());
                                sheet.AddEnterprisePlaceholder(
                                    L["Compliance mapping (ISO 27001, ISO 27017, ISO 27018, ISO 22301, NIS2, NIS2 Implementing Regulation, DORA, GDPR, PCI DSS, NIST CSF, NIST SP 800-53, CIS Controls, SOC 2, AgID, ACN, ENS, BSI C5, BSI IT-Grundschutz) is available in the Enterprise Edition."],
                                    L["Get Enterprise"]);
                            });

    protected void AddIssuesSheet(ExcelBuilder builder, JobResult result)
        => builder.AddSheet("Issues",
                            L["Active diagnostic issues"],
                            ToExcelRows(result.Details.Where(a => !a.IsIgnoredIssue)));

    protected void AddIgnoredIssuesSheet(ExcelBuilder builder, JobResult result)
        => builder.AddSheet("Ignored Issues",
                            L["Issues hidden from the active result"],
                            ToExcelRows(result.Details.Where(a => a.IsIgnoredIssue)));

    private static IEnumerable<object> ToExcelRows(IEnumerable<JobDetail> details)
        => details.OrderByDescending(a => a.Gravity)
                  .ThenBy(a => a.IdResource)
                  .Select(a => new
                  {
                      Id = a.IdResource,
                      a.ErrorCode,
                      Context = a.Context.ToString(),
                      SubContext = a.SubContext ?? string.Empty,
                      a.Description,
                      Gravity = a.Gravity.ToString(),
                      Change = a.Change?.ToString() ?? string.Empty,
                      FirstSeen = a.FirstSeen?.ToLocalTime().ToString("g") ?? string.Empty,
                  });

    protected Section CreateSection(Document document)
    {
        var section = document.AddSection();
        section.PageSetup.PageFormat = PageFormat.A4;
        section.PageSetup.TopMargin = Unit.FromMillimeter(10);
        section.PageSetup.BottomMargin = Unit.FromMillimeter(20);
        section.PageSetup.LeftMargin = Unit.FromMillimeter(10);
        section.PageSetup.RightMargin = Unit.FromMillimeter(10);
        return section;
    }

    protected string ChangeText(IssueChange? change)
        => change is null or IssueChange.Unchanged ? string.Empty : L[change.Value.ToString()];

    protected void AddIssuesSection(Section section, JobResult result)
    {
        AddSectionHeading(section, L["Issues"], L["Active diagnostic issues"]);
        AddResultsTable(section, result.Details.Where(a => !a.IsIgnoredIssue));

        if (result.ResolvedDetails.Count != 0)
        {
            section.AddPageBreak();
            AddSectionHeading(section, L["Resolved Issues"], L["Issues of the previous scan no longer found"]);
            AddResultsTable(section, result.ResolvedDetails);
        }

        var ignoredIssues = result.Details.Where(a => a.IsIgnoredIssue).ToList();
        if (ignoredIssues.Count != 0)
        {
            section.AddPageBreak();
            AddSectionHeading(section, L["Ignored Issues"], L["Issues hidden from the active result"]);
            AddResultsTable(section, ignoredIssues);
        }
    }

    protected void AddFooter(Section section)
    {
        var appSettings = SettingsService.GetAppSettings();

        var footer = section.Footers.Primary.AddTable();
        footer.Borders.Visible = false;

        var totalAvailableWidth = Unit.FromCentimeter(19);

        footer.AddColumn(totalAvailableWidth / 2);
        footer.AddColumn(totalAvailableWidth / 2);

        var row = footer.AddRow();
        row.TopPadding = 3;

        var leftCell = row.Cells[0];
        leftCell.Format.Alignment = ParagraphAlignment.Left;
        var datePara = leftCell.AddParagraph();
        datePara.AddText(DateTime.Now.ToString("dd/MM/yyyy") + " - " + L["Page"] + " ");
        datePara.AddPageField();
        datePara.AddText(" " + L["of"] + " ");
        datePara.AddNumPagesField();
        datePara.Format.Font.Size = 10;

        var rightCell = row.Cells[1];
        rightCell.Format.Alignment = ParagraphAlignment.Right;

        var poweredPara = rightCell.AddParagraph();
        poweredPara.Format.Alignment = ParagraphAlignment.Right;
        poweredPara.AddText("Powered by ");
        poweredPara.Format.Font.Size = 10;

        var hyperlink = poweredPara.AddHyperlink(appSettings.AppUrl, HyperlinkType.Web);
        hyperlink.AddText(appSettings.AppName);
        hyperlink.Font.Underline = Underline.Single;
        hyperlink.Font.Color = MigraDocColors.Blue;
        hyperlink.Font.Size = 10;
    }

    protected static MemoryStream Render(Document document)
    {
        var pdfRenderer = new PdfDocumentRenderer { Document = document };
        pdfRenderer.RenderDocument();
        var ms = new MemoryStream();
        pdfRenderer.PdfDocument.Save(ms);
        ms.Seek(0, SeekOrigin.Begin);
        return ms;
    }

    private void AddResultsTable(Section section, IEnumerable<JobDetail> results)
    {
        var table = section.AddTable();
        table.Borders.Width = 0.5;
        table.Format.Font.Size = 9;

        var totalAvailableWidth = Unit.FromCentimeter(19);

        // Wider Id column so long IDs like "access/user/cv4pve-admin@pve" wrap inside the cell
        // instead of overflowing onto the next column.
        table.AddColumn(totalAvailableWidth * 0.22);
        table.AddColumn(totalAvailableWidth * 0.13);
        table.AddColumn(totalAvailableWidth * 0.15);
        table.AddColumn(totalAvailableWidth * 0.32);
        table.AddColumn(totalAvailableWidth * 0.08);
        table.AddColumn(totalAvailableWidth * 0.10);

        var headerRow = table.AddRow();
        headerRow.Shading.Color = MigraDocColors.LightGray;
        headerRow.Cells[0].AddParagraph(L["Id"]);
        headerRow.Cells[1].AddParagraph(L["Context"]);
        headerRow.Cells[2].AddParagraph(L["SubContext"]);
        headerRow.Cells[3].AddParagraph(L["Description"]);
        headerRow.Cells[4].AddParagraph(L["Gravity"]);
        headerRow.Cells[5].AddParagraph(L["Change"]);
        headerRow.Format.Font.Bold = true;

        foreach (var item in results.OrderByDescending(a => a.Gravity).ThenBy(a => a.IdResource))
        {
            var row = table.AddRow();
            AddBreakableText(row.Cells[0], item.IdResource);
            row.Cells[1].AddParagraph(item.Context.ToString());
            // SubContext and Description can contain long unbroken tokens — typically .NET type
            // names or stack traces surfaced from API errors — that overflow the cell and spill
            // past the right margin of the page. Insert zero-width spaces after separators so
            // MigraDoc has wrap points inside the word.
            AddBreakableText(row.Cells[2], item.SubContext);
            AddBreakableText(row.Cells[3], item.Description);
            var cell = row.Cells[4];
            cell.AddParagraph(item.Gravity.ToString());
            ApplyGravityShading(cell, item.Gravity);
            row.Cells[5].AddParagraph(ChangeText(item.Change));
        }
    }

    /// <summary>
    /// Pastel background + dark foreground for gravity cells in PDF tables.
    /// Same palette as the Excel conditional formatting — keeps the two reports visually consistent.
    /// </summary>
    protected static void ApplyGravityShading(Cell cell, DiagnosticResultGravity gravity)
    {
        var (bg, fg) = GravityPalette(gravity);
        cell.Shading.Color = Color.FromRgb(bg.R, bg.G, bg.B);
        cell.Format.Font.Color = Color.FromRgb(fg.R, fg.G, fg.B);
    }

    /// <summary>
    /// Pastel palette shared between PDF and Excel for gravity/status cells.
    /// Returns (background, foreground) as standard <see cref="System.Drawing.Color"/>.
    /// </summary>
    protected static (System.Drawing.Color Background, System.Drawing.Color Foreground) GravityPalette(DiagnosticResultGravity gravity) => gravity switch
    {
        DiagnosticResultGravity.Critical => (System.Drawing.Color.FromArgb(0xF8, 0xD7, 0xDA), System.Drawing.Color.FromArgb(0x72, 0x1C, 0x24)),
        DiagnosticResultGravity.Warning => (System.Drawing.Color.FromArgb(0xFF, 0xF3, 0xCD), System.Drawing.Color.FromArgb(0x85, 0x64, 0x04)),
        DiagnosticResultGravity.Info => (System.Drawing.Color.FromArgb(0xD1, 0xEC, 0xF1), System.Drawing.Color.FromArgb(0x0C, 0x54, 0x60)),
        DiagnosticResultGravity.Ok => (System.Drawing.Color.FromArgb(0xD4, 0xED, 0xDA), System.Drawing.Color.FromArgb(0x15, 0x57, 0x24)),
        _ => (System.Drawing.Color.White, System.Drawing.Color.Black),
    };

    // MigraDoc breaks paragraphs only at whitespace. Long tokens like
    // "access/user/cv4pve-admin@pve" have no spaces and overflow the cell.
    // Insert zero-width spaces after every separator so the renderer can wrap.
    private static void AddBreakableText(Cell cell, string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            cell.AddParagraph(string.Empty);
            return;
        }

        const char zws = '​';
        var withBreaks = new System.Text.StringBuilder(text.Length * 2);
        foreach (var ch in text)
        {
            withBreaks.Append(ch);
            if (ch is '/' or '\\' or '.' or '@' or '-' or '_' or ':')
            {
                withBreaks.Append(zws);
            }
        }
        cell.AddParagraph(withBreaks.ToString());
    }
}
