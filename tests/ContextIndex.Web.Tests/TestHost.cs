using ContextIndex.Web.Components.UI;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Web.Tests;

/// <summary>bUnit context with the UI services (toasts, confirmations, shell state) and the real localization resources.</summary>
internal static class TestHost
{
    public static BunitContext Create()
    {
        var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        context.Services.AddLocalization(o => o.ResourcesPath = "Resources");
        context.Services.AddScoped<ToastService>();
        context.Services.AddScoped<ConfirmService>();
        context.Services.AddScoped<ShellState>();
        return context;
    }

    /// <summary>Repository root (the folder containing ContextIndex.sln).</summary>
    public static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "ContextIndex.sln"))) directory = directory.Parent;
        return directory?.FullName ?? throw new InvalidOperationException("Repository root not found.");
    }
}
