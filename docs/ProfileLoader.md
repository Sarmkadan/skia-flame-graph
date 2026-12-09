# ProfileLoader Class

## Responsibilities

`ProfileLoader.Validate(path, limits, logger)` checks a profile path before any file is opened.
`SpeedscopeParser.ParseFile` calls it first, so every failure below is raised before
JSON parsing starts.

Checks run in this order:

| Check | Exception | Message names |
|-------|-----------|---------------|
| `path` is null | `ArgumentNullException` | parameter `path` |
| `path` is empty or whitespace | `ArgumentException` | parameter `path` |
| `limits` has a zero or negative value | `ArgumentOutOfRangeException` | the limit |
| No file exists at `path` (directories included) | `FileNotFoundException` | the path (`FileName` is set) |
| Extension is not `.json` (case-insensitive) | `NotSupportedException` | the extension and the path |
| File length is greater than `ParseLimits.MaxFileBytes` | `ParseLimitExceededException` | `MaxFileBytes`, limit and actual size |

`ParseLimitExceededException` derives from `FormatException`, so existing handlers for
malformed input still catch it. `ArgumentNullException` derives from `ArgumentException`.

## Logging

`Validate` and `SpeedscopeParser.ParseFile` take an optional `ILogger`. When it is omitted,
`NullLogger.Instance` is used and nothing is logged. Messages are emitted with
`[LoggerMessage]` source generators:

| Event | Level | Event id | Fields |
|-------|-------|----------|--------|
| File accepted by `Validate` | Information (1000) | `path`, `size` in bytes, `format` (`speedscope`) |
| Successful parse | Information (1001) | `path`, `profileType`, `frames`, `durationMs` |
| Malformed input (JSON or document error, or a warning from the parser such as an unbalanced close event or an out-of-range frame) | Warning (1002) | `path`, `detail` |

Malformed-input warnings from the parser are logged after the tree is built. JSON and
`FormatException` failures are logged before they are rethrown.

## Example

```csharp
ProfileLoader.Validate("app.speedscope.json", new ParseLimits { MaxFileBytes = 64 * 1024 * 1024 }, logger);
```

Both `ProfileLoader.Validate` and `SpeedscopeParser.ParseFile` use the same size limit.
The size limit is set with `ParseLimits`; see [ParseLimits.md](ParseLimits.md).
