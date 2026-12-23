// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Buffers.Binary;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using ContextIndex.Tests.Shared;

namespace ContextIndex.IntegrationTests.Indexing;

/// <summary>
/// The PDF helper of ContextIndex Engine in a published self-contained build (docs/design/ENGINE-ADOPTION.md, G16): such a build has no .NET
/// host to start the engine's assembly with, so the server and the command-line tool start themselves with the helper arguments, and their
/// <c>Main</c> must read the file before anything else starts. The test publishes both programs self-contained for this platform (as
/// scripts/release/build-artifact.sh does), starts each as the engine would and reads a PDF file through it. Opt-in and slow (two publishes):
/// set CONTEXTINDEX_PDF_HELPER_PUBLISH=1.
/// </summary>
public sealed class PdfHelperPublishTests(ITestOutputHelper output)
{
    [Theory]
    [InlineData("src/ContextIndex.Cli/ContextIndex.Cli.csproj", "contextindex")]
    [InlineData("src/ContextIndex.Web/ContextIndex.Web.csproj", "ContextIndex.Web")]
    public async Task The_published_self_contained_program_reads_a_pdf_file_as_the_helper(string project, string executable)
    {
        Assert.SkipUnless(Environment.GetEnvironmentVariable("CONTEXTINDEX_PDF_HELPER_PUBLISH") == "1", "Set CONTEXTINDEX_PDF_HELPER_PUBLISH=1 to publish and run.");
        var root = PluginLoaderTests.FindRepositoryRoot();
        Assert.SkipWhen(root is null, "Repository sources are not available.");
        var folder = Path.Combine(Path.GetTempPath(), "contextindex-pdf-helper-" + Path.GetFileNameWithoutExtension(project) + "-" + Guid.NewGuid().ToString("N")[..8]);
        try
        {
            var publish = await RunAsync("dotnet", ["publish", Path.Combine(root!, project), "-c", "Release", "-r", RuntimeInformation.RuntimeIdentifier,
                "--self-contained", "true", "-m:2", "-nodeReuse:false", "-o", folder]);
            Assert.True(publish == 0, $"dotnet publish {project} failed with {publish}");
            var path = Path.Combine(folder, executable + (OperatingSystem.IsWindows() ? ".exe" : ""));
            Assert.True(File.Exists(path), path);

            var pdf = AttachmentFixtures.Pdf(["First page of the helper test", "Second page zqxhelperpage"], title: "Helper test");
            var watch = Stopwatch.StartNew();
            var answer = await HelperAsync(path, pdf);
            var measured = $"{executable}: helper answered in {watch.ElapsedMilliseconds} ms ({answer.Length} characters)";
            output.WriteLine(measured);
            await File.AppendAllLinesAsync(Path.Combine(Path.GetTempPath(), "contextindex-pdf-helper-publish.txt"), [measured], TestContext.Current.CancellationToken);

            Assert.Contains("zqxhelperpage", answer, StringComparison.Ordinal);
            Assert.Contains("\"Number\":2", answer, StringComparison.Ordinal);
        }
        finally
        {
            try { Directory.Delete(folder, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    /// <summary>
    /// Starts the program as the engine starts a helper (protocol of engine 0.1.0-preview.2 and preview.3): the helper writes its ready line, then takes a request
    /// (its number and length, 8 and 4 bytes little-endian, then the file) and answers with the same number, the length and the text as JSON.
    /// The input stays open until the answer is read; the helper ends when its input ends.
    /// </summary>
    private static async Task<string> HelperAsync(string path, byte[] pdf)
    {
        using var process = Process.Start(new ProcessStartInfo(path, ["--contextindex-pdf-helper", "10000", "8000000"])
        {
            UseShellExecute = false, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
        })!;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromMinutes(1));
        var errors = process.StandardError.ReadToEndAsync(timeout.Token);
        var stdout = process.StandardOutput.BaseStream;
        var ready = new byte["contextindex-pdf-2\n".Length];
        await stdout.ReadExactlyAsync(ready, timeout.Token);
        Assert.Equal("contextindex-pdf-2\n", Encoding.UTF8.GetString(ready));

        const long request = 0x1234_5678_9abc_def0;
        var header = new byte[12];
        BinaryPrimitives.WriteInt64LittleEndian(header, request);
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(8), pdf.Length);
        await process.StandardInput.BaseStream.WriteAsync(header, timeout.Token);
        await process.StandardInput.BaseStream.WriteAsync(pdf, timeout.Token);
        await process.StandardInput.BaseStream.FlushAsync(timeout.Token);

        await stdout.ReadExactlyAsync(header, timeout.Token);
        Assert.Equal(request, BinaryPrimitives.ReadInt64LittleEndian(header));
        var answer = new byte[BinaryPrimitives.ReadInt32LittleEndian(header.AsSpan(8))];
        await stdout.ReadExactlyAsync(answer, timeout.Token);
        process.StandardInput.Close();
        await process.WaitForExitAsync(timeout.Token);
        Assert.True(await errors is "", "standard error: " + await errors);
        return Encoding.UTF8.GetString(answer);
    }

    private async Task<int> RunAsync(string file, IReadOnlyList<string> arguments)
    {
        using var process = Process.Start(new ProcessStartInfo(file, arguments) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true })!;
        var stdout = process.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
        var stderr = process.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
        await process.WaitForExitAsync(TestContext.Current.CancellationToken);
        var text = await stdout + await stderr;
        output.WriteLine(text.Length > 4000 ? text[^4000..] : text);
        return process.ExitCode;
    }
}
