using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.WebUtilities;

namespace ContextIndex.Web.Components.Shared.Embeddings;

public partial class ModelSupportLink
{
    private const string DefaultTarget = "https://github.com/context-index/ContextIndex/issues/new";

    [Parameter]
    public string? Target { get; set; }
    [Parameter, EditorRequired]
    public string Repository { get; set; } = "";
    [Parameter, EditorRequired]
    public string Revision { get; set; } = "";
    [Parameter]
    public string? File { get; set; }
    [Parameter, EditorRequired]
    public string Codes { get; set; } = "";
    [Parameter]
    public EventCallback OnOpened { get; set; }

    private string Href
    {
        get
        {
            var url = Uri.TryCreate(this.Target, UriKind.Absolute, out var uri) && uri.Scheme is "https" or "mailto"
                ? uri.AbsoluteUri : DefaultTarget;
            if (uri?.Scheme == "mailto")
                return QueryHelpers.AddQueryString(url, new Dictionary<string, string?>
                {
                    ["subject"] = this.Repository,
                    ["body"] = $"{this.Repository} @ {this.Revision}\n{this.File}\n{this.Codes}",
                });
            return QueryHelpers.AddQueryString(url, new Dictionary<string, string?>
            {
                ["template"] = "model-support.yml", ["repository"] = this.Repository, ["revision"] = this.Revision,
                ["file"] = this.File, ["checks"] = this.Codes,
            });
        }
    }
}
