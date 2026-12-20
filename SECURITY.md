# Security Policy

## Supported Versions

| Version | Supported |
| ------- | --------- |
| 1.0.x (`Mafesoft.Logging.Ostrakon*`) | :white_check_mark: |

## Reporting a Vulnerability

Please **do not open a public issue** for a security problem.

Report it privately with [GitHub private vulnerability reporting](https://github.com/fmazzant/Ostrakon/security/advisories/new)
(**Security** tab → **Report a vulnerability**), describing:

- the affected package and version;
- how to reproduce the problem;
- the impact you expect.

You will receive an answer as soon as possible. When the problem is confirmed, a fixed version is released and
the advisory is published with credit to the reporter, unless you prefer to stay anonymous.

## What ends up in the logs

Ostrakon writes what the application logs, as it is: the message, its arguments, the scopes and the whole text of the
exceptions. It does not mask anything. Keep passwords, tokens, connection strings and personal data out of the log
calls, or out of the targets whose readers should not see them.

The same entries can also reach the **fallback files** and the **self-log**, in `logs/fallback` by default, when a
target cannot write: give that folder the same permissions as the log files.

## Secrets in the configuration

The value of a key of `Logging:Ostrakon` is often a connection string or an endpoint with an API key. Keep it where the
application keeps its other secrets (user secrets, environment variables, a key vault), not in an `appsettings.json`
committed to the repository; the standard configuration of .NET reads all of them into the same section.

A client application (.NET MAUI, desktop) must never contain the connection string of a database or a storage account:
anyone can extract it from the package. On a client send the logs only to an endpoint of your own (`ToHttp`) or to
a collector (`ToOpenTelemetry`), and let the server write to the databases. An API key sent with `ToHttp` can be
extracted too: let it identify the application, not grant more than writing logs, and limit the requests on the server. See [.NET MAUI](docs/maui.md).
