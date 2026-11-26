// The media tool: see tools/media/README.md. Also reachable as `dotnet run --project tools/showcase -- media <command>`.
// UTF-8 output: the translation commands print every UI language (Arabic, Greek), also into pipes on Windows.
System.Console.OutputEncoding = new System.Text.UTF8Encoding(false);
return ContextIndex.Media.Cli.MediaCli.Execute(args);
