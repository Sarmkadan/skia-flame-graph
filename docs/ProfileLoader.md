# ProfileLoader Class

## Responsibilities

`ProfileLoader.Validate(path, limits)` checks a profile path before any file is opened.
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

## Example

```csharp
ProfileLoader.Validate("app.speedscope.json", new ParseLimits { MaxFileBytes = 64 * 1024 * 1024 });
```

Both `ProfileLoader.Validate` and `SpeedscopeParser.ParseFile` use the same size limit.
The size limit is set with `ParseLimits`; see [ParseLimits.md](ParseLimits.md).
