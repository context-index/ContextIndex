using System.Text.Json;
namespace ContextIndex.Web.Components.Pages.Admin;

public partial class SignInPolicyPage
{
    private string? savedDraft;
    private bool IsDirty => this.policy is not null && (this.savedDraft != JsonSerializer.Serialize(this.policy) || !string.IsNullOrEmpty(this.twilioToken) || !string.IsNullOrEmpty(this.httpAuthValue));

}
