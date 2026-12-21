# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## What this repo is

A .NET 10 port of the Anthropic Academy course "Building with the Claude API" (the original is Python and Jupyter). Each lesson gets runnable C# code plus a Hungarian lesson note. `docs/README.md` is the hub. It holds the Python → .NET differences and the known environment and API quirks (the per-lesson syllabus table was removed on 2026-12-21, when the repo went public; the notes are listed by number in `docs/lessons/`). Read it before starting a new lesson.

Since 2026-12-21 the repo also hosts the follow-up course "Model Context Protocol: Advanced topics". It extends `DocumentMcpServer/` + `DocumentMcpClient/`. Its hub is `docs/mcp-advanced/README.md`, with notes in `docs/mcp-advanced/lessons/NN-<slug>.md` and snapshots in `docs/mcp-advanced/lessons/code/NN-<File>` (numbering restarts at 01). The course teaches MCP before the 2026-07-28 spec revision, which deprecated sampling, logging and roots; SDK 2.4.0 negotiates 2026-07-28 by default, so each note records how the feature behaves on both protocol versions. Both MCP csproj files suppress the SDK's obsolete warning `MCP9005` on purpose. Commit subject for this course: `MCP Advanced NN. lecke: <English lesson title>`.

Language convention: code identifiers are in English. XML doc comments, inline comments, console output, lesson notes and commit messages are in Hungarian.

## Commands

```powershell
dotnet build ClaudeApiKurzus.slnx                      # builds all three projects
dotnet run --project ClaudeApiKurzus                   # runs the current lesson's Program.cs
dotnet run --project DocumentMcpClient                 # MCP CLI chat (starts the server itself)
dotnet run --project DocumentMcpClient -- --list-tools # client smoke test without Claude
dotnet run --project DocumentMcpClient -- --summarize "text"           # MCP Advanced lesson 2: call the summarize tool directly (sampling only, no chat)
dotnet run --project DocumentMcpClient -- --summarize-document report.pdf
dotnet run --project DocumentMcpClient -- --research "condenser tower" # lesson 3: log + progress notifications; set $env:MCP_PROTOCOL_VERSION = "2025-11-25" to get logs
dotnet run --project DocumentMcpClient -- --add 1 3           # lesson 4: the walkthrough add tool (2 s, log + progress)
dotnet run --project DocumentMcpClient -- --root C:\Videos   # lesson 6: chat with an allowed folder (repeatable); list_roots, read_dir, file_info stay inside it
dotnet run --project DocumentMcpServer -- --http http://127.0.0.1:5790 --session-mode Stateful   # lesson 9: the server over Streamable HTTP (default mode: Stateless)
```

- There is no test project. You verify a lesson by running it and checking the console output, which goes into the lesson note's "Kimenet" section.
- `ClaudeApiKurzus/Program.cs` ends with `Console.ReadLine()`. When you run it non-interactively, pipe in empty input so the process can exit.
- The MCP client starts the server with `dotnet run --no-build`. Build the client first: its `ProjectReference` with `ReferenceOutputAssembly="false"` also builds the server. Without that build the server binary is stale or missing.
- The client also reads stdin and exits on `exit` or EOF. Piped input is echoed back, and a leading BOM is stripped.

## Secrets and configuration

- Since 2026-12-21 the Anthropic key lives in the gitignored `ClaudeApiKurzus/appsettings.Local.json` under `Anthropic:ApiKey`. Both apps create the client with `AppSettings.CreateAnthropicClient(AppSettings.Load())`; `DocumentMcpClient` links `AppSettings.cs` and both appsettings files from the `ClaudeApiKurzus` project, so there is one key file. The old `ANTHROPIC_API_KEY` user environment variable is only a fallback when the setting is empty.
- Other keys (e.g. VoyageAI) go in the gitignored `ClaudeApiKurzus/appsettings.Local.json`. `AppSettings.Load()` layers `appsettings.json` → `appsettings.Local.json` → environment variables (`VoyageAI__ApiKey`).
- Default model is `claude-haiku-5-5`, for cheap experiments. The MCP client honors a `CLAUDE_MODEL` override.

## Architecture

**`ClaudeApiKurzus/`** (console app, course chapters 1–6 and 9). `Program.cs` is rewritten for every lesson. It holds only that lesson's experiment. The reusable parts live in folders and grow lesson by lesson:
- `Claude/ClaudeChat.cs` is the central wrapper over the official `Anthropic` SDK (13.9.0). It provides thread-safe token accounting (including cache write/read), the tool-use loop (`RunConversationAsync`, which handles `tool_use` and `pause_turn`), and prompt-caching breakpoints (`cache`, `cacheMessages`). Its `ToParams` method rebuilds response blocks as request blocks: the C# SDK has no `.ToParam()`. Server-tool blocks (web search, code execution) and cited text are round-tripped through raw JSON (`FromRawUnchecked`). Thinking blocks must keep their signature. Any new response block type must be added to `ToParams`, otherwise it throws `NotSupportedException`.
- `Evaluation/` holds the prompt evaluator from chapters 2–3. All chapter-3 prompt versions use `meal-plan-dataset.json`, so their scores stay comparable.
- `Tools/` holds the tool functions and schemas from chapter 4. `Rag/` holds the RAG pieces from chapter 5: chunker, VoyageAI embeddings over raw `HttpClient`, vector index, BM25, and a multi-index retriever.
- `Workflows/` holds the chapter-9 workflow patterns. `EvaluatorOptimizer.cs` (lesson 61) is a generic producer → grader → feedback loop with a round limit. It takes two delegates and does not depend on Claude. `Parallelization.cs` (lesson 62) runs independent branches with `Task.WhenAll` behind a `SemaphoreSlim` and times each branch; the aggregation step is left to the caller. `Router.cs` (lesson 64) classifies the input, then runs exactly one branch from a case-insensitive `category → handler` map, with an optional fallback branch.
- Sample data files (`report.md`, `images/`, `earth.pdf`/`earth.txt`, `streaming.csv`) are copied to the output folder via the csproj. Code loads them from `AppContext.BaseDirectory`. A new data file needs its own `<None ... CopyToOutputDirectory>` entry.

**`DocumentMcpServer/` + `DocumentMcpClient/`** (chapter 7, `ModelContextProtocol` 2.4.0):
- The server is a stdio MCP server. Since MCP Advanced lesson 9 it can also run over Streamable HTTP (`--http <url> [--session-mode Stateless|Stateful|StatefulForInitializeClients]`, ASP.NET Core via `ModelContextProtocol.AspNetCore`); the SDK default mode is Stateless, which disables logging levels and server-to-client requests. Its tools, resources and prompts are discovered by attribute (`WithToolsFromAssembly` and similar) over an in-memory `DocumentStore`. stdout is the JSON-RPC channel, so all logging must go to stderr.
- The client gets the server's project path from `AssemblyMetadata` that the csproj bakes in, and launches it as a child process. Extra CLI args are paths to further server projects. The client does not copy `ClaudeChat.cs`: it compiles it as a linked file (`<Compile Include="..\ClaudeApiKurzus\Claude\ClaudeChat.cs" Link=...>`). Changes to `ClaudeChat.cs` affect both apps.

## Known API/SDK quirks (details in docs/README.md)

- SDK 13.x sends API version `2026-10-21`. On that version `temperature`/`top_p`/`top_k` return 400 on every model, and assistant prefill is rejected. Use prompt-based steering and structured output (`OutputConfig` + JSON schema) instead.
- Haiku 5.5 and Opus 5.5 use adaptive thinking by default. `Content[0]` may be a `ThinkingBlock`, so collect `TextBlock`s instead of indexing. Thinking tokens count against `MaxTokens`, so long-form calls use 16 000. The old `budget_tokens` returns 400 on Haiku 5.5.
- `PathMap` in the csproj is a leftover workaround for Windows Smart App Control. SAC has been off since 2026-11-23.

## Per-lesson workflow

A lesson commit (subject `NN. lecke: <English lesson title>`) typically includes:
1. code changes in the relevant project;
2. a new `docs/lessons/NN-<slug>.md` note with these sections: Miről szól / Python → C# / A kód lényege / Kimenet / Az eredmény értelmezése / Amit magammal viszek / Buktatók / Következő lépés;
3. snapshots of the lesson's changed code and results in `docs/lessons/code/NN-<File>` (because `Program.cs` and shared files change every lesson);
4. a paragraph in `docs/README.md` if the architecture changed (the MCP Advanced hub still keeps a syllabus table).

## Working rules (agreed with the repo owner, not derivable from the code)

- Never print key values. Check a key only by length, prefix type (e.g. `sk-ant-usr`) or equality. (Before 2026-12-21 API runs had to go through PowerShell because Git Bash did not see the user-level `ANTHROPIC_API_KEY`; with the appsettings key this no longer matters.)
- Before every commit, grep the staged diff (`git diff --cached`) for the API key prefix; the count must be 0. Since 2026-12-21 the GitHub repo is public: anything committed is published, so also keep personal paths (the Windows username) and private data out of committed outputs.
- Commit messages are Hungarian and end with a `Co-Authored-By:` trailer for Claude.
- Downloading course files or running installers needs the owner's explicit yes first. Downloads go into their own scratch folder and are reviewed before anything is copied into the repo.
