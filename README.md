# FarmAgent

A small C# console app that builds a tool-calling AI agent from scratch on top of the
[Anthropic Messages API](https://docs.claude.com/en/api/messages) — no Anthropic SDK
dependency, just `HttpClient` and `System.Text.Json` from the .NET base class library.

It's themed around a farm (fields, soil moisture, irrigation) as a nod to agritech, but the
agent loop itself is generic — swap the tools out and it becomes an agent for anything.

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

## Why this project exists

This started as a way to learn C# by building something with actual moving parts:
an HTTP client, JSON (de)serialization of a genuinely awkward polymorphic API shape,
and an agent loop — rather than a todo-list tutorial app. It's also deliberately
*not* wired to any Anthropic C# SDK, so every part of the request/response cycle is
visible and hackable.

## Requirements

- [.NET 8 SDK](https://dotnet.microsoft.com/download)
- An Anthropic API key ([console.anthropic.com](https://console.anthropic.com))

No NuGet packages are required — everything here uses only the .NET base class
library (`System.Net.Http`, `System.Text.Json`).

## Running it

```bash
export ANTHROPIC_API_KEY=sk-ant-...
cd src/FarmAgent
dotnet run
```

Optionally set `ANTHROPIC_MODEL` to override the default model (`claude-sonnet-5`).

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

## Project structure

```
src/FarmAgent/
  Program.cs              entry point, REPL loop
  Anthropic/
    AnthropicClient.cs    HTTP wrapper around POST /v1/messages
    Agent.cs              the tool-calling loop
  Models/
    ContentBlock.cs        polymorphic content block + custom JSON converter
    MessagesApi.cs         request/response DTOs
  Tools/
    ITool.cs               tool interface + registry
    CalculatorTool.cs
    WeatherTool.cs
    FarmDataTool.cs
src/FarmAgent.Tests/
  TestFramework.cs         tiny [Fact]-attribute + Assert helpers (see below)
  Program.cs               reflection-based test runner
  CalculatorToolTests.cs
  FarmDataToolTests.cs
  ContentBlockTests.cs
```

## Tests

```bash
cd src/FarmAgent.Tests
dotnet run
```

18 tests cover the calculator's parser, the farm-data tool's actions and edge
cases, and — the trickiest part of this codebase — round-tripping the
polymorphic `ContentBlock` JSON through the custom converter. None of them
touch the network, so they run without an API key.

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
- Persist conversation history to disk so the agent remembers across runs.
- Swap `WeatherTool` for a real HTTP call to a weather API.
- Point `FarmDataTool` at a real backend (a small ASP.NET Core Web API + a
  database is a natural companion project) instead of an in-memory dictionary.
- Add streaming (`"stream": true` in the request, then parse Server-Sent Events)
  so responses appear token-by-token instead of all at once.
- Swap the hand-rolled test runner for real xUnit and wire up a GitHub Actions
  workflow that runs `dotnet test` on every push.

## Notes

- No external NuGet packages are used, intentionally — everything here is the
  .NET base class library. Feel free to add packages (an official Anthropic
  SDK, a real HTTP client wrapper, etc.) once you're comfortable with what's
  happening underneath.
- The weather and farm data are simulated for demo purposes — the `note` field
  in the weather tool's response and the code comments say so explicitly.
