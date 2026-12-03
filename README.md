# Independentsoft.Pst 2.0.340: re-parsing an embedded appointment occurrence runs out of memory

A recurring appointment with one edited occurrence stores that occurrence as an embedded message
attachment (`IPM.OLE.CLASS.{00061055-0000-0000-C000-000000000046}`). In **Independentsoft.Pst
2.0.340**, `Attachments[0].EmbeddedMessage.Save(stream)` succeeds. But `new Independentsoft.Msg.Message(stream)`
on the saved bytes never returns, and memory grows without bound. Without a heap cap it reached
5.6 GB in about 30 seconds before the process was killed.

This is a regression. In **2.0.200** the same steps complete, but the re-parsed occurrence has lost
its message class, its start/end times and its named properties. 2.0.340 fixed that data loss, and its
reader now fails on exactly the messages the fix preserves.

## Run it

Requires the .NET 10 SDK. Packages come from nuget.org.

```bash
dotnet test                          # Independentsoft.Pst 2.0.340 (default)
dotnet test -p:PstVersion=2.0.200    # any other published version
```

The `.csproj` caps the GC heap at 1 GB (`System.GC.HeapHardLimit`), so the runaway parse fails within
seconds with `OutOfMemoryException` instead of using up the machine's memory.

The tests assert the **correct** behavior, so they fail while the bug exists and pass once it is fixed.
Each test logs the library version, the in-memory occurrence, the saved size and the re-parsed result.
GitHub Actions runs both versions on every push ([`.github/workflows/repro.yml`](.github/workflows/repro.yml)),
and each job's summary page shows the results.

| Test | Input |
| --- | --- |
| `Msg_file_edited_occurrence_survives_save_and_reparse` | `Recurrence Test.msg` |
| `Pst_item_edited_occurrence_survives_save_and_reparse` | `oom-issue.pst`, folder `Test Calendar` |

Both inputs are read directly from `data/oom-issue.zip`.

## Expected

Re-parsing the saved occurrence returns within normal memory and keeps:

- class `IPM.OLE.CLASS.{00061055-0000-0000-C000-000000000046}`
- start 2026-12-10 19:00 UTC, end 19:30 UTC (14:00–14:30 US Eastern)
- its named properties

## Actual

| Input | 2.0.200 | 2.0.340 |
| --- | --- | --- |
| `Recurrence Test.msg` | Saves 32,768 bytes. Re-parse returns `IPM.Note`, start/end `0001-01-01`, 0 named properties. | Saves 36,864 bytes. **Re-parse throws `OutOfMemoryException`.** |
| `oom-issue.pst` | Saves 61,440 bytes. Re-parse returns `IPM.Note`, start/end `0001-01-01`. | Saves 61,440 bytes. **Re-parse throws `OutOfMemoryException`.** |

Where 2.0.340 runs out of memory:

```text
at Independentsoft.Msg.Message.ReadMultipleValues(DirectoryEntryList directoryEntries, Property property)
at Independentsoft.Msg.Message.ParseMessageProperties(DirectoryEntryList directoryEntries, IDictionary`2 namedPropertyIdTable)
at Independentsoft.Msg.Message.Parse(CompoundFile compoundFile)
at Independentsoft.Msg.Message.Parse(Stream stream)
at Independentsoft.Msg.Message.Open(Stream stream)
at Independentsoft.Msg.Message..ctor(Stream stream)
```

## Notes

- **The reader is at fault, not only the writer.** 2.0.340 also runs out of memory parsing the 32,768-byte
  embedded message that 2.0.200 saved from `Recurrence Test.msg`.
- In 2.0.200 the in-memory occurrence from the PST is correct (19:00–19:30 UTC, 13 named properties).
  The data is lost on save and re-parse. From the MSG, 2.0.200 already loses it in memory.
- Observation only: from the MSG, 2.0.340's in-memory occurrence has 60 named properties
  (`ExtendedProperties.Count`), the same as its parent. The embedded copy may carry the parent's whole
  named-property list. From the PST it has 13 (parent: 50).
- Release-notes items that look related: "Embedded messages are copied whole" and
  "More robust reading of … embedded messages".

## Input files

`data/oom-issue.zip` holds the two files below, as exported from Outlook and unmodified. They contain
the reporter's name and work email address.

- `Recurrence Test.msg`: made in classic Outlook for Windows. A new weekly recurring appointment with no
  attendees. One occurrence was edited with "Just this one" and moved to 2026-12-10 14:00–14:30
  (US Eastern). Saved with File → Save As → Outlook Message Format – Unicode.
- `oom-issue.pst`: the same appointment, created in a local Outlook data file, in the folder
  `Top of Outlook data file/Test Calendar`.

## Environment

- .NET SDK 10.0.402 on macOS arm64, and GitHub Actions `ubuntu-latest` (x64)
- Independentsoft.Pst 2.0.200 and 2.0.340 from nuget.org
- xUnit v3 4.0.3
