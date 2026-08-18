# FarmAgent

![build-and-test](https://github.com/DevLujain/FarmAgent/actions/workflows/build-and-test.yml/badge.svg)

A C# console app that builds a tool-calling AI agent from scratch on top of the
[Anthropic Messages API](https://docs.claude.com/en/api/messages), wired together with
the standard .NET application patterns (dependency injection, configuration, structured
logging, persistence) rather than one big `Main` method.

It's themed around a farm (fields, soil moisture, irrigation) as a nod to agritech, but
the agent loop itself is generic — swap the tools out and it becomes an agent for anything.

```
> What fields do I have?
  [calling tool: farm_data({"action":"list_fields"})]
You have three fields: North Olive Grove (Olives, 2.4 ha, 38% soil moisture),
South Tomato Plot (Tomatoes, 0.8 ha, 22% soil moisture), and East Almond Row
(Almonds, 1.6 ha, 55% soil moisture).

> The tomato plot feels dry, what's the weather like there and should I irrigate?
  [calling tool: get_weather({"location":"South Tomato Plot"})]
  [calling tool: farm_data({"action":"get_field","field_id":"field-2"})]
Soil moisture there is 22%, which is on the low side, and there's no rain in the
forecast. I'd irrigate it soon.
```

## What this demonstrates

- **HTTP + JSON from first principles**: a hand-rolled Anthropic API client using only
  `HttpClient` and `System.Text.Json` — no SDK — including a custom `JsonConverter<T>`
  for a genuinely awkward polymorphic API shape (Anthropic's "content block" is a
  discriminated union C# doesn't support natively).
- **Agent-loop / tool-calling architecture**: the actual mechanics behind "AI agent"
  products, not just an API call.
- **Dependency injection, configuration, and structured logging** via
  `Microsoft.Extensions.Hosting` — the same generic-host pattern ASP.NET Core itself
  builds on, applied here to a console app.
- **Persistence** behind an interface, with two implementations: a zero-dependency
  default (JSON files) and an optional EF Core + SQLite version, swappable via DI
  without touching calling code.
- **CI**: GitHub Actions builds and runs the test suite on every push.

## Tech stack

C# · .NET 8 · Anthropic Messages API · Microsoft.Extensions.Hosting/DependencyInjection/
Configuration/Logging/Options · (optional) EF Core + SQLite

## Requirements

- [.NET 8 SDK](https://dotnet.microsoft.com/download)
- An Anthropic API key ([console.anthropic.com](https://console.anthropic.com))

The main app and its test project use **zero external NuGet packages** — DI,
configuration, and logging come from the ASP.NET Core shared framework via a
`FrameworkReference`, which ships with the .NET SDK install and needs no package
restore. (The optional EF Core persistence project is the one exception — see below.)

## Running it

```bash
export ANTHROPIC_API_KEY=sk-ant-...
cd src/FarmAgent
dotnet run
```

Settings live in `appsettings.json` (model, max tokens, tool-turn limit, log level) and
can be overridden with environment variables, e.g. `FarmAgent__Model=claude-opus-4-8`.
The API key is deliberately not in `appsettings.json` — it's read from the
`ANTHROPIC_API_KEY` environment variable only, so it never ends up committed to source
control.

Each run starts a new conversation and saves it to `data/conversations/{id}.json` as you
chat, so history isn't lost — see **Persistence** below.

## How it works

**The agent loop** (`Anthropic/Agent.cs`) is the core idea, and it's genuinely just this:

1. Send the conversation so far, plus a list of tool descriptions, to Claude.
2. If the reply is plain text, you're done — show it to the user.
3. If the reply contains `tool_use` blocks, Claude is asking to call one or more
   tools. Run them locally, package the results as `tool_result` blocks, append
   both the assistant's request and your results to the conversation, and go
   back to step 1.
4. Repeat until Claude stops asking for tools (or a turn limit is hit, as a safety net).

Claude never executes anything itself — it only ever asks, in JSON, "please call
`get_weather` with `{"location": "Massa"}`". Your code decides whether and how to
actually do that. This is worth sitting with, because it's the whole trick behind
every "AI agent" product: an LLM that's good at deciding *what* to call and *when*,
wired to a loop that actually calls it.

**Tools** (`Tools/`) each implement `ITool`: a name, a description (this is what
Claude reads to decide when to use the tool — write it like documentation), a
JSON Schema for the arguments, and an `ExecuteAsync` method. Three are included:

- `calculator` — hand-written recursive-descent expression parser (`+ - * /`,
  parentheses). LLMs are unreliable at exact arithmetic, so this is a classic
  "give it a tool instead of making it guess" example.
- `get_weather` — **simulated** weather data (deterministic per location/day).
  Swap the body of `ExecuteAsync` for a real API call (e.g.
  [Open-Meteo](https://open-meteo.com), no key required) as a next step.
- `farm_data` — an in-memory mock "farm" with a few fields. One tool, several
  actions (`list_fields` / `get_field` / `record_irrigation`) — a common pattern
  for keeping the tool list short. The natural next step here is pointing this
  at a real backend instead of an in-memory dictionary.

**The Anthropic API shape** (`Models/ContentBlock.cs`) is the trickiest bit, and
the most useful thing to actually read if you want to understand C# JSON
handling better. A "content block" in the Messages API is a discriminated union —
it's a `text` block *or* a `tool_use` block *or* a `tool_result` block, each with
different fields, distinguished by a `"type"` string. `System.Text.Json` doesn't
support this natively (no built-in discriminated unions in C#), so
`ContentBlockJsonConverter` is a custom `JsonConverter<T>` that reads the `type`
field first and decides how to parse the rest. This pattern — custom converter
keyed off a discriminator field — comes up constantly when C# talks to real-world
JSON APIs, so it's worth understanding rather than skipping past.

**Dependency injection, configuration, and logging** (`Program.cs`) use
`Host.CreateApplicationBuilder`, the same generic-host builder ASP.NET Core's
`WebApplicationBuilder` is built on. Instead of `new`-ing up `AnthropicClient`,
`ToolRegistry`, and `Agent` by hand in `Main`, they're registered with an
`IServiceCollection` and resolved from an `IServiceProvider`. Settings bind from
`appsettings.json` into a strongly-typed `FarmAgentSettings` class via the options
pattern (`IOptions<T>`) instead of scattered `IConfiguration["Key"]` string lookups.
Logging goes through `ILogger<T>`, injected into `AnthropicClient` and `Agent`, so
you get structured, leveled log output (`info:`/`fail:` with category names) instead
of ad-hoc `Console.WriteLine` debugging.

## Persistence

Conversation history is saved behind an `IConversationRepository` interface
(`Persistence/`), with two implementations:

- **`JsonFileConversationRepository`** (default, registered in `Program.cs`) — one
  JSON file per conversation under `data/conversations/`. Zero dependencies, works
  out of the box. Fine for a single-user CLI tool; not safe for concurrent writers
  and offers no querying beyond "load this whole conversation."
- **`EfCoreConversationRepository`** (`src/FarmAgent.Persistence.EfCore/`, optional) —
  real EF Core + SQLite, with a proper `DbContext`, entities, and foreign keys. This
  is the more "production backend" version, and the one worth pointing to if EF Core
  specifically is what you want to demonstrate.

Because both implement the same interface, swapping one for the other is a one-line
change in `Program.cs`'s DI registration — nothing in `Agent.cs` needs to change.

### Enabling EF Core persistence

The EF Core project needs one NuGet package that isn't restored by default. To turn
it on:

```bash
cd src/FarmAgent.Persistence.EfCore
dotnet restore
cd ../..
dotnet sln add src/FarmAgent.Persistence.EfCore/FarmAgent.Persistence.EfCore.csproj
```

Then in `src/FarmAgent/FarmAgent.csproj`, add a project reference:

```xml
<ItemGroup>
  <ProjectReference Include="../FarmAgent.Persistence.EfCore/FarmAgent.Persistence.EfCore.csproj" />
</ItemGroup>
```

And in `Program.cs`, replace the `JsonFileConversationRepository` registration with:

```csharp
using FarmAgent.Persistence.EfCore;
using Microsoft.EntityFrameworkCore;

builder.Services.AddDbContext<FarmAgentDbContext>(options =>
    options.UseSqlite($"Data Source={settings.DatabasePath}"));
builder.Services.AddScoped<IConversationRepository, EfCoreConversationRepository>();
```

(and call `db.Database.EnsureCreated()` once at startup, or add proper EF Core
migrations with `dotnet ef migrations add InitialCreate` if you want schema
versioning.)

**Note on verification**: this sandbox's network access doesn't reach `nuget.org`,
so `FarmAgent.Persistence.EfCore` is the one part of this repo that could not be
build-tested before being committed — everything else (the main app, the test
project, and the CI workflow) was fully built, run, and verified end-to-end,
including a real request against the live Anthropic API. The EF Core code follows
standard, well-documented patterns, but run `dotnet build` after the steps above to
confirm on your machine before relying on it.

## Project structure

```
src/FarmAgent/
  Program.cs                entry point: DI/config/logging setup, REPL loop
  appsettings.json           model, token limits, log level
  Configuration/
    FarmAgentSettings.cs     strongly-typed settings (options pattern)
  Anthropic/
    AnthropicClient.cs       HTTP wrapper around POST /v1/messages
    Agent.cs                 the tool-calling loop
  Models/
    ContentBlock.cs           polymorphic content block + custom JSON converter
    MessagesApi.cs            request/response DTOs
  Tools/
    ITool.cs                  tool interface + registry
    CalculatorTool.cs
    WeatherTool.cs
    FarmDataTool.cs
  Persistence/
    ConversationRepository.cs interface + default JSON-file implementation
src/FarmAgent.Tests/
  TestFramework.cs           tiny [Fact]-attribute + Assert helpers
  Program.cs                 reflection-based test runner
  CalculatorToolTests.cs
  FarmDataToolTests.cs
  ContentBlockTests.cs
src/FarmAgent.Persistence.EfCore/   (optional - see "Enabling EF Core persistence")
  FarmAgentDbContext.cs
  Entities.cs
  EfCoreConversationRepository.cs
.github/workflows/
  build-and-test.yml         CI: builds and runs the test suite on every push
```

## Tests

```bash
cd src/FarmAgent.Tests
dotnet run
```

18 tests cover the calculator's parser, the farm-data tool's actions and edge
cases, and — the trickiest part of this codebase — round-tripping the
polymorphic `ContentBlock` JSON through the custom converter. None of them
touch the network, so they run without an API key, and they run automatically
on every push via GitHub Actions (see the badge at the top of this file).

This uses a ~60-line hand-rolled test runner (`TestFramework.cs`) instead of
xUnit, purely because this project's whole premise is zero external
dependencies. It works the same way real test frameworks do under the hood:
a `[Fact]` attribute marks test methods, reflection discovers and invokes
them, and any thrown exception counts as a failure. Once you're comfortable
with what it's doing, swapping in real xUnit (`dotnet add package xunit`)
is a good exercise and the more normal choice for a production project.

## Ideas for extending it

Roughly in order of effort:

- Add a new tool (e.g. a unit converter, or a "days until harvest" calculator)
  and a couple of tests for it.
- Swap `WeatherTool` for a real HTTP call to a weather API.
- Point `FarmDataTool` at a real backend (a small ASP.NET Core Web API + a
  database is a natural companion project) instead of an in-memory dictionary.
- Enable the EF Core persistence project (see above) and add proper migrations.
- Add streaming (`"stream": true` in the request, then parse Server-Sent Events)
  so responses appear token-by-token instead of all at once.
- Swap the hand-rolled test runner for real xUnit.

## Notes

- The main app and tests use zero external NuGet packages, intentionally — DI,
  configuration, and logging come from the ASP.NET Core shared framework via a
  `FrameworkReference`, not a package restore. Feel free to add packages (an
  official Anthropic SDK, a real HTTP client wrapper, etc.) once you're
  comfortable with what's happening underneath.
- The weather and farm data are simulated for demo purposes — the `note` field
  in the weather tool's response and the code comments say so explicitly.
