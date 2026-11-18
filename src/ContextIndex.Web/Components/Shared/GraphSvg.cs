using System.Globalization;
using ContextIndex.Modules.Knowledge;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Web;

namespace ContextIndex.Web.Components.Shared;

/// <summary>
/// Node-link rendering of a dependency graph as inline SVG (layered by distance, see <see cref="GraphLayout"/>).
/// Built with the render tree API instead of Razor markup so that SVG <c>&lt;text&gt;</c> elements are emitted verbatim.
/// </summary>
public sealed class GraphSvg : ComponentBase
{
    [Parameter, EditorRequired] public IReadOnlyList<GraphNode> Nodes { get; set; } = [];
    [Parameter, EditorRequired] public IReadOnlyList<GraphEdge> Edges { get; set; } = [];
    [Parameter] public string? RootKey { get; set; }
    /// <summary>downstream | upstream | both.</summary>
    [Parameter] public string? Direction { get; set; }
    [Parameter] public string? AriaLabel { get; set; }
    /// <summary>Suffix shown on nodes that are unresolved references (localized by the caller).</summary>
    [Parameter] public string UnresolvedLabel { get; set; } = "unresolved";
    /// <summary>Invoked with the entity key when a node is clicked or activated with the keyboard.</summary>
    [Parameter] public EventCallback<string> OnNodeClick { get; set; }

    private GraphLayout.Result layout = new([], [], 0, 0);

    protected override void OnParametersSet() => layout = GraphLayout.Compute(Nodes, Edges, RootKey, Direction);

    private static string F(double value) => value.ToString("0.#", CultureInfo.InvariantCulture);

    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        builder.OpenElement(0, "div");
        builder.AddAttribute(1, "class", "ci-graph");
        builder.OpenElement(2, "svg");
        builder.AddAttribute(3, "xmlns", "http://www.w3.org/2000/svg");
        builder.AddAttribute(4, "width", F(layout.Width));
        builder.AddAttribute(5, "height", F(layout.Height));
        builder.AddAttribute(6, "viewBox", $"0 0 {F(layout.Width)} {F(layout.Height)}");
        builder.AddAttribute(7, "role", "img");
        builder.AddAttribute(8, "aria-label", AriaLabel ?? "Dependency graph");

        // Arrow markers, one per certainty color.
        builder.OpenElement(9, "defs");
        foreach (var certainty in new[] { "verified", "documented", "inferred", "unknown" })
        {
            builder.OpenElement(10, "marker");
            builder.AddAttribute(11, "id", "ci-arrow-" + certainty);
            builder.AddAttribute(12, "viewBox", "0 0 10 10");
            builder.AddAttribute(13, "refX", "9");
            builder.AddAttribute(14, "refY", "5");
            builder.AddAttribute(15, "markerWidth", "7");
            builder.AddAttribute(16, "markerHeight", "7");
            builder.AddAttribute(17, "orient", "auto-start-reverse");
            builder.OpenElement(18, "path");
            builder.AddAttribute(19, "d", "M0,0 L10,5 L0,10 z");
            builder.AddAttribute(20, "fill", Ui.CertaintyStroke(certainty));
            builder.CloseElement();
            builder.CloseElement();
        }
        builder.CloseElement();

        foreach (var edge in layout.Edges)
        {
            var certainty = MarkerCertainty(edge.Certainty);
            builder.OpenElement(30, "path");
            builder.AddAttribute(31, "class", "ci-edge");
            builder.AddAttribute(32, "d", edge.Path);
            builder.AddAttribute(33, "stroke", Ui.CertaintyStroke(edge.Certainty));
            if (edge.Dashed) builder.AddAttribute(34, "stroke-dasharray", "5 4");
            builder.AddAttribute(35, "marker-end", $"url(#ci-arrow-{certainty})");
            builder.AddAttribute(36, "data-from", edge.From);
            builder.AddAttribute(37, "data-to", edge.To);
            builder.OpenElement(38, "title");
            builder.AddContent(39, $"{edge.From} —{edge.Kind}→ {edge.To} ({edge.Certainty})");
            builder.CloseElement();
            builder.CloseElement();
        }

        foreach (var node in layout.Nodes)
        {
            var key = node.Key;
            var css = "ci-node" + (node.IsRoot ? " ci-root" : "") + (node.Resolved ? "" : " ci-unresolved");
            builder.OpenElement(50, "g");
            builder.SetKey(key);
            builder.AddAttribute(51, "class", css);
            builder.AddAttribute(52, "transform", $"translate({F(node.X)},{F(node.Y)})");
            builder.AddAttribute(53, "tabindex", "0");
            builder.AddAttribute(54, "role", "link");
            builder.AddAttribute(55, "aria-label", $"{node.Name} ({node.Kind})");
            builder.AddAttribute(56, "data-key", key);
            builder.AddAttribute(57, "data-layer", node.Layer.ToString(CultureInfo.InvariantCulture));
            builder.AddAttribute(58, "onclick", EventCallback.Factory.Create<MouseEventArgs>(this, () => OnNodeClick.InvokeAsync(key)));
            builder.AddAttribute(59, "onkeydown", EventCallback.Factory.Create<KeyboardEventArgs>(this, e =>
                e.Key is "Enter" or " " ? OnNodeClick.InvokeAsync(key) : Task.CompletedTask));
            builder.OpenElement(60, "title");
            builder.AddContent(61, key);
            builder.CloseElement();
            builder.OpenElement(62, "rect");
            builder.AddAttribute(63, "width", F(GraphLayout.NodeWidth));
            builder.AddAttribute(64, "height", F(GraphLayout.NodeHeight));
            builder.AddAttribute(65, "rx", "7");
            builder.CloseElement();
            builder.OpenElement(66, "text");
            builder.AddAttribute(67, "class", "ci-node-name");
            builder.AddAttribute(68, "x", "10");
            builder.AddAttribute(69, "y", "19");
            builder.AddContent(70, Ui.Truncate(node.Name, 27));
            builder.CloseElement();
            builder.OpenElement(71, "text");
            builder.AddAttribute(72, "class", "ci-node-kind");
            builder.AddAttribute(73, "x", "10");
            builder.AddAttribute(74, "y", "35");
            builder.AddContent(75, node.Resolved ? node.Kind : node.Kind + " · " + UnresolvedLabel);
            builder.CloseElement();
            builder.CloseElement();
        }

        builder.CloseElement();
        builder.CloseElement();
    }

    private static string MarkerCertainty(string? certainty) => certainty?.ToLowerInvariant() switch
    {
        "verified" => "verified",
        "documented" => "documented",
        "inferred" or "potential" => "inferred",
        _ => "unknown",
    };
}
