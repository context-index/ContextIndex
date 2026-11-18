using Microsoft.Extensions.DependencyInjection;
using MudBlazor.Services;

namespace ContextIndex.Web.Tests;

/// <summary>bUnit context with MudBlazor and the real localization resources of the web project.</summary>
internal static class TestHost
{
    public static BunitContext Create()
    {
        var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        context.Services.AddMudServices();
        context.Services.AddLocalization(o => o.ResourcesPath = "Resources");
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
