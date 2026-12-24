# WAI 1.2.8 for Windows

Reliability release. Files are no longer lost from the indexing queue when a model fails to start, the MCP server reads only indexed files, settings can be cancelled, and autostart turned off in Task Manager stays off.

## Download and run

Choose **WinSearch.WAI-win-Setup.exe** for a per-user installation or **WinSearch.WAI-win-Portable.zip** for a portable copy. Windows x64; .NET and native runtimes are bundled. Models download separately on first run. Open search with **Ctrl+Space**.

The installer is unsigned: Windows may display an unknown-publisher warning. Check the release source and SHA256SUMS.txt before running it.

## Behaviour changes

- **Autostart turned off in Task Manager stays off.** Since 1.2.5 the app turned its autostart entry back on at every launch. It no longer does. To enable autostart again, tick it in WAI Settings or in Task Manager.
- **MCP tools work only with indexed files.** `read_document_content` and `get_document_info` refuse files that are not in the index or are outside the chosen folders. Agents that read other files through WAI need another tool for that.

## Fixes

- **Indexing**
  - If a model cannot start, the pass stops and the files stay in the queue instead of being marked as failed.
  - An empty folder list no longer removes files or vectors from the index.
  - A damaged index can be moved aside: the database is closed when opening it fails.
  - Git, FFmpeg and Tesseract helpers have time limits. Tesseract and its child processes are stopped after 10 seconds, and many warnings no longer make it hang.
- **Settings**
  - "Cancel" drops folder and language changes.
  - The window stays open when a value is rejected, and changes are applied once.
  - Clearing the index no longer freezes the window.
- **Search window**
  - Relevance percentages, the selected result and the gallery view are kept when the window is shown again or the theme changes.
  - The clear button follows the current theme.
- **MCP server**
  - Reports the application version instead of 1.0.5.
  - Uses the index of the active model and reads PDF text from the index.

## Internal changes

- The search code is split into stages; ranking rules are unchanged.
- Themes moved to XAML, and database errors that used to be hidden are now logged.

WAI project code uses MIT. Individual bundled components retain their own licenses; FFmpeg is LGPL-2.1-or-later in this build, dav1d is BSD-2-Clause and zlib uses the zlib license. Matching media source: [ffmpeg-corresponding-source.zip](https://github.com/ex-ru/win_search/releases/download/v1.2.8/ffmpeg-corresponding-source.zip).

## Updates and validation

The package identity remains **WinSearch.WAI**. Existing WAI settings and indexes under `%LocalAppData%\WAI` are retained.
