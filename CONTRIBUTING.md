# Contributing

Thanks for helping to improve Ostrakon! Bug reports, ideas and pull requests are welcome.

- **Bugs and proposals:** open an [issue](https://github.com/fmazzant/Ostrakon/issues) first, with a minimal
  example (the setup of `AddOstrakon`, the `Logging` section of `appsettings.json`, what was logged and what was
  written). For an API change or a new target, agree on the design in the issue before writing the code.
- **Security problems:** do not open a public issue, see [SECURITY.md](SECURITY.md).

## Build and test

Requirements: the .NET 10 SDK (pinned by `global.json`, any 10.0 feature band) and, for `samples/MauiSample` only,
the .NET MAUI workload.

```shell
dotnet build -c Release Ostrakon.slnx
dotnet test -c Release tests/Ostrakon.Tests
dotnet test -c Release tests/Ostrakon.Tutorial.Tests
dotnet pack -c Release -o ./artifacts Ostrakon.slnx
```

`tests/Ostrakon.Tutorial.Tests` runs every lesson of `samples/Ostrakon.Tutorial` and compares its output with the
first `text` block after the heading "Run it" of its chapter in [docs/tutorial](docs/tutorial/README.md): a change that
alters what a lesson prints must update its chapter in the same pull request.

`tests/Ostrakon.IntegrationTests` checks the remote targets against Azurite, the Cosmos emulator and Testcontainers:
it needs those services, so CI only builds it.

The common build settings are in `Directory.Build.props` (all the projects, the `<Version>` included) and
`src/Directory.Build.props` (the packages: the short project names mapped to `Mafesoft.Logging.*`, AOT compatibility,
the package metadata). The projects of the targets planned for a later version are placeholders with
`IsPackable=false`.

The *CI* workflow (`.github/workflows/ci.yml`) builds the libraries, the tests and the samples (except `MauiSample`)
and runs the unit tests and the tutorial tests on Linux and on Windows; the Linux job writes the code coverage summary
in the job page and uploads the full report. To get the coverage locally:
`dotnet test -c Release tests/Ostrakon.Tests --collect "XPlat Code Coverage"`.

## Code

- Nullable reference types are enabled: no new warnings, and no `!` operator without a comment that explains why it is safe.
- The packages are `IsAotCompatible`: no reflection in the core, no configuration binder; a new configuration key is
  read explicitly and registered with `OstrakonConfiguration.RegisterKey`.
- The calling thread stays free: only building the entry runs there. Anything that does I/O belongs to a target.
- Ostrakon never logs through itself: its own errors go to the self-log (`SelfLog.Write`).
- A new target has one required parameter, a `To<Name>(...)` method with a `minLevel`, a configuration key registered
  in a module initializer, and a default for every other setting, written in [Targets](docs/targets.md).

## Branches and pull requests

- `main` is the default branch; work on a branch per issue (e.g. `feat/14-split-by-level`) and open the pull request
  against `main`, linking the issue (`Closes #14`).
- Keep the commits focused: one logical change per commit, with a message that explains why.
- Every pull request must build and pass the tests, and update:
  - the tests;
  - the tutorial, for a change of behavior: a new chapter or a section of an existing one, with its lesson;
  - the README, the reference pages in [docs](docs) and the [design document](docs/DESIGN.md) when they describe what changed;
  - the `[x.y.z] - Unreleased` section of [CHANGELOG.md](CHANGELOG.md)
    ([Keep a Changelog](https://keepachangelog.com/en/1.1.0/) format).

Breaking changes are accepted only in a major version, with a note in the CHANGELOG.

## Releasing (maintainers)

1. Set `<Version>` in `Directory.Build.props`: every package of the repository has the same version.
2. Optionally, in `CHANGELOG.md` replace `Unreleased` with the release date (`## [1.0.0] - 2026-12-10`):
   the workflow does not check it.
3. Merge into `main`, then push the tag: `git tag v1.0.0 && git push origin v1.0.0`.
   The *NuGet* workflow (`.github/workflows/nuget.yml`) checks that the tag matches `<Version>`, runs the tests,
   publishes the packages with NuGet Trusted Publishing (environment `production`, no API key) and creates the GitHub
   Release with the notes of the `## [x.y.z]` section of the CHANGELOG (a missing section does not stop the publish).
   The setup is described at the top of the workflow file.
