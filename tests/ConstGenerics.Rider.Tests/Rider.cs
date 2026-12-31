using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using ConstGenerics.Tests.Shared;
using Xunit;

namespace ConstGenerics.Rider.Tests;

/// <summary>
/// The installed Rider on a hidden desktop, with the plugin as it is in this repository, and the sample solution open. It has settings, plugins
/// and caches of its own, so it neither sees nor changes those of the user. The tests ask it for the errors in a file
/// through its MCP server, which is off in Rider by default and only switched on in these settings. What the tests type is
/// in a script for the plugin that JetBrains tests its IDEs with, which comes with Rider.
/// </summary>
/// <remarks>
/// Settings of its own also means no licence, and Rider may ask for one in a window that nobody sees. So the tests copy
/// the <c>rider.key</c> in the settings folder of the user's Rider, or the file in the variable <c>RIDER_LICENSE_FILE</c>, and
/// delete the copy at the end.
/// </remarks>
public class Rider : IAsyncLifetime
{
    private const string Version = "2026.3"; // as in ConstGenerics.Rider.csproj

    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromMinutes(1) };
    private readonly string _work;
    private readonly string _license;
    private IDisposable? _turn;
    private Process? _process;
    private int _port;
    private int _requests;

    /// <summary>All texts that Rider has shown, for a test that fails.</summary>
    private readonly SortedSet<string> _texts = [];

    static Rider() => Package.HasRiderPlugin = true;

    public Rider()
    {
        _work = Package.CreateFolder(HasPlugin ? "rider" : "rider-without-plugin");
        _license = Path.Combine(_work, "config", "rider.key");
    }

    /// <summary>Whether the plugin is there from the start. If not, the package has to add it.</summary>
    protected virtual bool HasPlugin => true;

    internal SampleSolution Solution { get; private set; } = null!;

    /// <summary>The names in each completion list, in the order of <see cref="CompletionCase.All"/>.</summary>
    internal List<string[]> CompletionLists { get; } = [];

    internal string PluginsFolder => Path.Combine(_work, "plugins");

    internal string ConfigFolder => Path.Combine(_work, "config");

    /// <summary>Where Rider and its backend write their logs.</summary>
    internal string Logs => Path.Combine(_work, "log");

    public async ValueTask InitializeAsync()
    {
        string license = Environment.GetEnvironmentVariable("RIDER_LICENSE_FILE") is { Length: > 0 } file
            ? file
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "JetBrains", "Rider" + Version, "rider.key");
        if (!File.Exists(license))
        {
            throw new InvalidOperationException($"These tests need the licence of your Rider, but '{license}' doesn't exist. Activate Rider, or set RIDER_LICENSE_FILE.");
        }

        _turn = IdeTurn.Wait();
        Solution = new SampleSolution(HasPlugin ? "solution" : "solution-without-plugin");
        if (HasPlugin)
        {
            ZipFile.ExtractToDirectory(Package.RiderPlugin, PluginsFolder);
        }

        _port = FreePort();
        string options = Path.Combine(_work, "config", "options");
        Directory.CreateDirectory(options);
        File.WriteAllText(Path.Combine(options, "mcpServer.xml"), $"""
            <application>
              <component name="McpServerSettings">
                <option name="enableMcpServer" value="true" />
                <option name="consent" value="GRANTED" />
                <option name="mcpServerPort" value="{_port}" />
              </component>
            </application>
            """);
        // During a trial, Rider asks for feedback, in a window that waits for an answer.
        File.WriteAllText(Path.Combine(options, "other.xml"), """
            <application>
              <component name="PropertyService"><![CDATA[{
              "keyToString": {
                "evaluation.feedback.enabled": "false"
              }
            }]]></component>
            </application>
            """);
        string script = Path.Combine(_work, "completion.txt");
        if (HasPlugin)
        {
            CompletionCase.WriteFiles(Solution);
            File.WriteAllLines(script, CompletionCase.Script);
        }

        string properties = Path.Combine(_work, "idea.properties");
        string work = _work.Replace('\\', '/');
        File.WriteAllText(properties, $"""
            idea.config.path={work}/config
            idea.system.path={work}/system
            idea.plugins.path={work}/plugins
            idea.log.path={work}/log
            idea.initially.ask.config=never
            idea.trust.all.projects=true
            jb.privacy.policy.text=<!--999.999-->
            jb.consents.confirmation.enabled=false
            nosplash=true
            completion.command.report.dir={work}/completion
            {(HasPlugin ? $"testscript.filename={script.Replace('\\', '/')}" : "")}
            """);

        File.Copy(license, _license);
        Environment.SetEnvironmentVariable("RIDER_PROPERTIES", properties);
        _http.BaseAddress = new Uri($"http://127.0.0.1:{_port}/stream");
        _http.DefaultRequestHeaders.Accept.ParseAdd("application/json, text/event-stream");
        await Start();
        if (HasPlugin)
        {
            await ReadCompletionLists(); // first: the script types in the file that Rider shows
        }

        await Open(Solution.SourceFiles);
    }

    internal async Task Restart()
    {
        await Stop();
        _texts.Clear();
        _http.DefaultRequestHeaders.Remove("mcp-session-id");
        await Start();
        await Open(Solution.SourceFiles);
    }

    private async Task Start()
    {
        _process = HiddenDesktop.Start(Path.Combine(Find(), "bin", "rider64.exe"), $"\"{Solution.FullName}\"");
        await Connect();
        string[] files = Solution.SourceFiles.ToArray();
        for (var total = Stopwatch.StartNew(); await Problems(files[0]) is null; await Task.Delay(500))
        {
            Assert.True(
                total.Elapsed < TimeSpan.FromMinutes(2),
                "Rider didn't load the solution. If it shows a window, such as the one for the licence, it waits for an answer.");
        }
    }

    /// <summary>Ends Rider the hard way, since it could ask something. What it has written by then is what the next start finds.</summary>
    private async Task Stop()
    {
        if (_process is not null)
        {
            _process.Kill(entireProcessTree: true); // with its backend
            await _process.WaitForExitAsync();
            _process.Dispose();
            _process = null;
        }
    }

    /// <summary>Waits until Rider shows an error with some text in a project.</summary>
    internal async Task WaitForText(string project, string text)
    {
        string file = Solution.SourceFiles.Single(f => Path.GetFileName(Path.GetDirectoryName(f)) == project);
        var shown = Stopwatch.StartNew();
        for (var total = Stopwatch.StartNew(); !_texts.Any(t => t.StartsWith(Path.GetFileName(file), StringComparison.Ordinal) && t.Contains(text, StringComparison.Ordinal)); await Task.Delay(500))
        {
            Assert.True(total.Elapsed < TimeSpan.FromMinutes(3), $"Not shown:\n{text}\nShown:\n{string.Join("\n", _texts)}");

            // While Rider starts, it may leave out a file that isn't in front. It looks again when it shows it again.
            if (shown.Elapsed > TimeSpan.FromSeconds(10))
            {
                await Open([file]);
                shown.Restart();
            }

            await Problems(file);
        }
    }

    /// <summary>Waits for the end of the script. A list that is missing makes its test fail, not all.</summary>
    private async Task ReadCompletionLists()
    {
        string folder = Path.Combine(_work, "completion");
        string last = CompletionCase.All[^1].PathIn(Solution);
        for (var total = Stopwatch.StartNew(); total.Elapsed < TimeSpan.FromMinutes(4) && !await IsEdited(); await Task.Delay(200))
        {
        }

        string[] reports = Directory.Exists(folder) ? Directory.GetFiles(folder) : [];
        foreach (string report in reports.Order())
        {
            CompletionLists.Add([.. JsonNode.Parse(await File.ReadAllTextAsync(report))!["items"]!.AsArray().Select(i => i!["name"]!.GetValue<string>())]);
        }

        async Task<bool> IsEdited()
        {
            try
            {
                return await File.ReadAllTextAsync(last) != CompletionCase.All[^1].Code;
            }
            catch (IOException)
            {
                return false; // Rider is saving it
            }
        }
    }

    /// <summary>The marked lines and these are reported, and nothing else.</summary>
    internal async Task AssertProblems(IEnumerable<Problem> others)
    {
        List<Problem> expected = [.. Solution.Expected, .. others];
        List<Problem> shown = await WaitForProblems(problems => problems.ToHashSet().SetEquals(expected));
        Assert.True(
            shown.ToHashSet().SetEquals(expected),
            $"Unexpected:\n{string.Join("\n", shown.Except(expected))}\nMissing:\n{string.Join("\n", expected.Except(shown))}\nShown:\n{string.Join("\n", _texts)}");
    }

    /// <summary>
    /// Waits until Rider shows what is expected and stays that way for a while, then returns what it shows.
    /// If nothing has changed for a while, it returns what is there.
    /// </summary>
    private async Task<List<Problem>> WaitForProblems(Func<IReadOnlyCollection<Problem>, bool> expected)
    {
        string[] files = [.. Solution.SourceFiles];
        var total = Stopwatch.StartNew();
        var since = Stopwatch.StartNew();
        var shown = Stopwatch.StartNew();
        var unchanged = Stopwatch.StartNew();
        string before = "";
        while (true)
        {
            var problems = new List<Problem>();
            bool complete = true;
            foreach (string file in files)
            {
                if (await Problems(file) is { } found)
                {
                    problems.AddRange(found);
                }
                else
                {
                    complete = false; // still loading
                }
            }

            bool isExpected = complete && expected(problems);
            string now = string.Join(",", problems.Order(Comparer<Problem>.Create((a, b) => string.CompareOrdinal(a.ToString(), b.ToString()))));
            if (!complete || now != before)
            {
                before = now;
                unchanged.Restart();
            }

            if (!isExpected)
            {
                since.Restart();
            }

            if ((isExpected && since.Elapsed >= TimeSpan.FromSeconds(2)) || unchanged.Elapsed > TimeSpan.FromSeconds(20) || total.Elapsed > TimeSpan.FromMinutes(2))
            {
                Assert.True(complete, "Rider didn't analyze all files. If it shows a window, such as the one for the licence, it waits for an answer.");
                return problems.Distinct().ToList();
            }

            // On a busy computer, Rider may have shown a file before the package was ready. It looks again when it shows it again.
            if (!isExpected && shown.Elapsed > TimeSpan.FromSeconds(10))
            {
                await Open(files);
                shown.Restart();
            }

            await Task.Delay(500);
        }
    }

    /// <summary>xunit also calls this after <see cref="InitializeAsync"/> has failed.</summary>
    public async ValueTask DisposeAsync()
    {
        _http.Dispose();
        await Stop();
        if (File.Exists(_license))
        {
            File.Delete(_license);
        }

        _turn?.Dispose();
    }

    /// <summary>
    /// Shows files in the editor. In files that aren't open, Rider reports its own errors, but not those that come from the
    /// package.
    /// </summary>
    private async Task Open(IEnumerable<string> files)
    {
        foreach (string file in files)
        {
            await Ask("open_file_in_editor", new JsonObject { ["filePath"] = Relative(file) });
        }
    }

    /// <summary>Replaces some text in the editor, or takes that back.</summary>
    internal async Task Replace(string file, string oldText, string newText)
    {
        string text = File.ReadAllText(file);
        string[] before = text.Split('\n');
        string[] after = text.Replace(oldText, newText).Split('\n');
        JsonNode? result = await Ask("apply_patch", new JsonObject
        {
            ["patch"] = $"*** Begin Patch\n*** Update File: {Relative(file)}\n@@\n{string.Concat(before.Select(l => $"-{l}\n"))}{string.Concat(after.Select(l => $"+{l}\n"))}*** End Patch\n",
        });
        Assert.True(result?["isError"]?.GetValue<bool>() != true, result?.ToJsonString());
    }

    /// <summary>The text in the editor, which Rider may not have saved yet.</summary>
    internal async Task<string> Read(string file)
    {
        JsonNode? result = await Ask("read_file", new JsonObject { ["file_path"] = Relative(file) });
        return string.Join("\n", ((string)result!["content"]![0]!["text"]!).Split('\n').Select(line => Regex.Replace(line, @"^L\d+: ", "")));
    }

    /// <summary>What Rider says about the symbol at the <c>|</c> in some text of a file: its declaration, and the tooltip without its links.</summary>
    internal async Task<(string Declaration, string Tooltip)> Hover(string file, string text)
    {
        string code = File.ReadAllText(file);
        int start = code.IndexOf(text.Replace("|", ""), StringComparison.Ordinal);
        Assert.True(start >= 0, $"'{text}' isn't in the file.");
        start += text.IndexOf('|');
        JsonNode? result = await Ask("get_symbol_info", new JsonObject
        {
            ["filePath"] = Relative(file),
            ["line"] = code[..start].Count(c => c == '\n') + 1,
            ["column"] = start - code.LastIndexOf('\n', start - 1),
        });
        Assert.True(result?["isError"]?.GetValue<bool>() != true, result?.ToJsonString());
        JsonNode info = result!["structuredContent"]!;
        string tooltip = Regex.Replace((string)info["documentation"]!, @"\[([^\]]*)\]\(psi_element:[^)]*\)", "$1").Replace("**", "").Replace('\u00A0', ' ');
        return ((string?)info["symbolInfo"]?["declarationText"] ?? "", (string?)info["symbolInfo"]?["name"] + "\n" + tooltip);
    }

    /// <summary>Asks for something in the solution.</summary>
    internal Task<JsonNode?> Ask(string tool, JsonObject arguments)
    {
        arguments["rootFolder"] = Path.GetDirectoryName(Solution.FullName);
        return Call("tools/call", new JsonObject { ["name"] = tool, ["arguments"] = arguments });
    }

    internal string Relative(string file) => Path.GetRelativePath(Path.GetDirectoryName(Solution.FullName)!, file).Replace('\\', '/');

    /// <summary>What Rider shows in one file, or null if it can't say yet.</summary>
    private async Task<List<Problem>?> Problems(string file)
    {
        JsonNode? result;
        try
        {
            result = await Ask("get_file_problems", new JsonObject { ["filePath"] = Relative(file), ["errorsOnly"] = false, ["timeout"] = 30_000 });
        }
        catch (TaskCanceledException)
        {
            return null;
        }

        if (result?["isError"]?.GetValue<bool>() == true || result?["structuredContent"]?["errors"] is not JsonArray errors
            || result["structuredContent"]!["timedOut"]?.GetValue<bool>() == true)
        {
            return null;
        }

        foreach (JsonNode? e in errors)
        {
            _texts.Add($"{Path.GetFileName(file)}({e!["line"]}): {e["severity"]} {e["description"]}");
        }

        return errors.Where(e => e!["severity"]!.GetValue<string>() == "ERROR")
            .Select(e => new Problem(Path.GetFileName(Path.GetDirectoryName(file))!, Path.GetFileName(file), e!["line"]!.GetValue<int>())).ToList();
    }

    private async Task Connect()
    {
        for (var total = Stopwatch.StartNew(); ; await Task.Delay(500))
        {
            try
            {
                await Call("initialize", new JsonObject
                {
                    ["protocolVersion"] = "2025-03-26",
                    ["capabilities"] = new JsonObject(),
                    ["clientInfo"] = new JsonObject { ["name"] = "ConstGenerics tests", ["version"] = "1" },
                });
                return;
            }
            catch (HttpRequestException) when (total.Elapsed < TimeSpan.FromMinutes(2) && !_process!.HasExited)
            {
                // Rider is still starting
            }
        }
    }

    private async Task<JsonNode?> Call(string method, JsonObject parameters)
    {
        using HttpResponseMessage response = await _http.PostAsJsonAsync("", new JsonObject
        {
            ["jsonrpc"] = "2.0",
            ["id"] = ++_requests,
            ["method"] = method,
            ["params"] = parameters,
        });
        response.EnsureSuccessStatusCode();
        if (response.Headers.TryGetValues("mcp-session-id", out IEnumerable<string>? session))
        {
            _http.DefaultRequestHeaders.Remove("mcp-session-id");
            _http.DefaultRequestHeaders.Add("mcp-session-id", session);
        }

        return (await response.Content.ReadFromJsonAsync<JsonNode>())?["result"];
    }

    /// <summary>The folder in the variable <c>RIDER_HOME</c>, or the one the installer uses.</summary>
    internal static string Find()
    {
        string programs = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "JetBrains");
        return Environment.GetEnvironmentVariable("RIDER_HOME")
            ?? (Directory.Exists(programs) ? Directory.GetDirectories(programs, $"JetBrains Rider {Version}*").Order().LastOrDefault() : null)
            ?? throw new InvalidOperationException($"These tests need Rider {Version}. Set RIDER_HOME to its folder.");
    }

    private static int FreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }
}
