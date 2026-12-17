# Procedural Level Map Generator

An interactive procedural level map prototype developed for **Directive Zero**, an independent game currently in development.

The prototype allows users to generate, explore and interact with branching level maps set within the game's environment.

## Getting Started

**Requirement:** .NET 8 SDK.

From the repository's root directory, run:

```sh
dotnet run --project ConsoleApp -- serve
```

Open [**http://localhost:8765/**](http://localhost:8765/) in your web browser.

## How to Use

1. Select your map generation settings, including seed and party size.
2. Generate a map.
3. Select available nodes to progress through the map.
4. Explore different routes, encounters and service locations.
5. Complete encounters and checkpoints to unlock further progression.

Using the same seed and generation settings allows you to reproduce a map.

## Automated Testing

To run the included validation and acceptance checks:

```sh
dotnet run --project ConsoleApp -- check
```

## Development Status

This is a standalone, work-in-progress prototype of Directive Zero's level generation system, not the complete game. It demonstrates procedural generation, route validation, interactive interfaces and reproducible testing.
