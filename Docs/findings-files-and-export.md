# Files and `/export`

What the router takes and returns when a file's content or an export is moved over the management connection. Measured on
7.25.3, 7.21.5 and 6.49.21 (2026-12-30). The code is `FileConnectionExtensions` and `ExportCommandExtensions` in
`tik4net.objects`; WinBox native has a file transfer of its own
([winbox-native-m2-protocol.md](winbox-native-m2-protocol.md) §25.8) and none of the limits below.

## 1. Downloading

`/file/read file= offset= chunk-size=` (RouterOS 7) returns 1 to 32768 bytes a call. An offset equal to the size returns
nothing; one beyond it is refused, *chunk out of file bounds*. RouterOS 6 has no such command, and the `contents` field
of `/file` is printed only for a small file, 4095 bytes at most.

**The bytes do not survive as text.** The API returns them exactly, but a client decodes a word as UTF-8; the console
rewrites control characters. So the library reads base64 in a script:

```
:put [:convert ([/file/read file="N" offset=O chunk-size=K as-value]->"data") to=base64]
```

through `/execute as-string`, which every transport but WinBox native returns exactly.

## 2. Uploading

`/file/add name= contents=` and `/file/set contents=` take at most **60 000 bytes**; 61 440 are refused with *contents too
long*, and `add` then leaves an empty file behind. There is no append: the library sends the file in base64 pieces and
each script writes `(what is there) . (the piece)`.

A piece is limited by the line it travels in:

| Transport | Limit |
|---|---|
| API | a word of 65 535 bytes or more: the router closes the connection |
| the consoles, over IP and over the MAC layer | none met: 24 576 bytes as base64 pass on all of them, 40 000 on Telnet |

The library sends 24 576 bytes a piece. It **reads** 4 096 at a time on the MAC-layer consoles: MAC-Telnet lost part of
answers with 24 576 ([findings-mactelnet.md](findings-mactelnet.md)).

## 3. A script's failure is its output

`/execute as-string` never traps for an error inside the script: the message is the output (*failure: no such file*,
*bad command name …*). So a download accepts nothing but base64, an upload ends with `:put ok`, and an export has to
start with `#`. A missing file has two texts: *no such file* and *input does not match any value of file*.

**A file is not there at once on 7.21.5.** After `/system/backup/save` or `/export file=` has ended, `/file` lists it and
`/file/read` opens it only a moment later. The library looks again for two seconds.

## 4. Rows: delete, rename, directories

| | RouterOS 6.49.21 | RouterOS 7.21.5, 7.25.3 |
|---|---|---|
| `/file/remove` of a file | yes | yes |
| `/file/remove` of a directory that is not empty | not measured | deletes the content too, without asking |
| `/file/add type=directory` | no `add` | yes, with the directories above it |
| `/file/set name=` | *unknown parameter*; the native window `[72]` answers success and changes nothing | renames or moves, a directory with its content; creates a missing directory |

A name that is taken is refused by both `add` and `set`: *failure: file already exists*, *failure: directory already
exists*, on native error `0xFE0007`. `TikTrapClassifier` makes all of them `TikAlreadyHaveSuchItemException`.

**A path through a missing directory is answered with *not enough permissions (9)***, on native `0xFE0009`, by the native
transfer always and by `/file/read` right after the directory was deleted. So `DownloadFile` asks `/file` whether the row
exists before it reports a refusal. `/file/add` creates a missing directory; for the native upload the library sends that
`add` itself and uploads again.

## 5. `/export`

Over the API and REST `/export` answers with an empty `!done`: no text, no error. With `file=` it writes `<name>.rsc` on
RouterOS 6 and 7. The text comes from a script, `ExecuteScript("/export")`, on RouterOS 7; RouterOS 6 has no `as-string`,
and there only a console prints it.

| | RouterOS 6 | RouterOS 7 |
|---|---|---|
| secrets by default | shown | hidden |
| `hide-sensitive` | accepted | accepted |
| `show-sensitive` | unknown argument | accepted |

An export the router cannot finish has a line `#error exporting "<menu>" …` in place of that menu and ends normally.
`Export` throws `TikExportIncompleteException` with the text.
