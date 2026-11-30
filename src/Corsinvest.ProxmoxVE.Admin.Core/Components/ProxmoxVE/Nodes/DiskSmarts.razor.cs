/*
 * SPDX-FileCopyrightText: Copyright Corsinvest Srl
 * SPDX-License-Identifier: AGPL-3.0-only
 */
using Corsinvest.ProxmoxVE.Api.Shared.Models.Node;

namespace Corsinvest.ProxmoxVE.Admin.Core.Components.ProxmoxVE.Nodes;

public partial class DiskSmarts(IAdminService adminService) : IRefreshableData, INode, IClusterName
{
    [EditorRequired, Parameter] public string ClusterName { get; set; } = default!;
    [Parameter] public string Node { get; set; } = default!;
    [Parameter] public string Disk { get; set; } = default!;
    [Parameter] public string Style { get; set; } = default!;

    private bool IsLoading { get; set; }
    private NodeDiskSmart Data { get; set; } = default!;

    protected override Task OnInitializedAsync() => RefreshDataAsync();
    public async Task RefreshDataAsync()
    {
        IsLoading = true;
        var client = await adminService[ClusterName].GetPveClientAsync();
        var data = await client.GetDiskSmart(Node, Disk);
        data.Text = (data.Text ?? string.Empty).Replace("\n", "<br>");
        Data = data;
        Kpis = BuildKpis(data.Attributes ?? []);
        IsLoading = false;
    }

    private record Kpi(string Title, string Value, string? Caption, string State);

    private IEnumerable<Kpi> Kpis { get; set; } = [];

    private static readonly int[] CriticalIds = [5, 196, 197, 198];

    private static double? Number(object? value)
    {
        var text = value?.ToString()?.Trim();
        if (string.IsNullOrEmpty(text)) { return null; }

        var length = 0;
        while (length < text.Length && (char.IsDigit(text[length]) || (text[length] == '.' && length > 0))) { length++; }

        return length > 0 && double.TryParse(text[..length], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var number)
                ? number
                : null;
    }

    private static NodeDiskSmart.NodeDiskSmartAttribute? Find(IEnumerable<NodeDiskSmart.NodeDiskSmartAttribute> attributes, params int[] ids)
        => ids.Select(id => attributes.FirstOrDefault(a => Number(a.Id) == id)).FirstOrDefault(a => a != null);

    private static readonly string[] LifeAttributeNames = ["Percent_Life", "Life_Left", "Lifetime_Remain", "Media_Wearout"];

    private static NodeDiskSmart.NodeDiskSmartAttribute? FindLife(IEnumerable<NodeDiskSmart.NodeDiskSmartAttribute> attributes)
        => LifeAttributeNames.Select(name => attributes.FirstOrDefault(a => (a.Name ?? string.Empty).Contains(name, StringComparison.OrdinalIgnoreCase)
                                                                             && Number(a.Value) != null))
                             .FirstOrDefault(a => a != null);

    private IEnumerable<Kpi> BuildKpis(IEnumerable<NodeDiskSmart.NodeDiskSmartAttribute> attributes)
    {
        var items = new List<Kpi>();

        if (Number(Find(attributes, 194, 190)?.Raw) is double temperature)
        {
            items.Add(new(L["Temperature"],
                          $"{temperature:0} °C",
                          null,
                          temperature > 60 ? "ko" : temperature > 50 ? "warn" : "ok"));
        }

        if (Number(Find(attributes, 9)?.Raw) is double hours)
        {
            var days = hours / 24;
            items.Add(new(L["Power on"],
                          days >= 365 ? L["{0} years", (days / 365).ToString("0.0")] : L["{0} days", days.ToString("0")],
                          $"{hours:0} h",
                          "neutral"));
        }

        var life = FindLife(attributes);
        if (life != null && Number(life.Value) is double remaining)
        {
            items.Add(new(L["Life remaining"],
                          $"{remaining:0}%",
                          life.Name,
                          remaining < 20 ? "ko" : remaining < 50 ? "warn" : "ok"));
        }

        var critical = CriticalIds.Select(id => Find(attributes, id)).Where(a => a != null).ToArray();
        if (critical.Length > 0)
        {
            var count = critical.Sum(a => Number(a!.Raw) ?? 0);
            items.Add(new(L["Bad sectors"],
                          $"{count:0}",
                          L["Reallocated, pending, uncorrectable"],
                          count > 0 ? "ko" : "ok"));
        }

        return items;
    }

    private static bool IsFailing(NodeDiskSmart.NodeDiskSmartAttribute item)
        => Number(item.Threshold) is double threshold
           && threshold > 0
           && Number(item.Value) is double value
           && value <= threshold;

    private static void RowRender(RowRenderEventArgs<NodeDiskSmart.NodeDiskSmartAttribute> args)
    {
        var item = args.Data!;
        if (IsFailing(item) || !string.IsNullOrWhiteSpace(item.Fail?.ToString()?.Trim('-', ' ')))
        {
            args.SetRowStyleError();
        }
        else if (Number(item.Id) is double id && CriticalIds.Contains((int)id) && Number(item.Raw) > 0)
        {
            args.SetRowStyleWarning();
        }
    }
}
