# Version 1.1.0

Everything since **v1.0.0**: a built-in bug reporter that sends a report privately to the editor's author, from a summary, a description and one click. Tested on Soulbrandt 0.2.1 and 0.2.2 with USA-region saves (`BLUS30443`) and on decrypted PS3 saves. Needs the .NET 8 Desktop Runtime.

---

## Bug reports

- **Help > Report a bug...** opens a *Report a bug* window: a short summary, *What happened?* (what you did, what you expected, what happened instead, and whether it's in the editor or only in the game) and one box, **Attach report files (Recommended)**, ticked to start. *What's in them?* lists the files; without them, a fix can't be promised.
- **Asks first.** **Send report** lists every file it will send and says where it goes: privately to the editor's author, used only to fix bugs, and deleted if you ask. Nothing is sent unless you click *Yes*.
- **Sent privately.** A *Sending your bug report* window shows *Gathering files*, *Packing the report*, *Sending*, then *Done*, and the editor says *Sent. Thank you for the report!* No GitHub account is needed and nothing is made public. The *Sent* message shows the report's id; to have a report deleted, open an issue on the editor's GitHub page with that id.
- **If sending fails** (no internet, the service is busy or down, or the report is over 2 MB), the editor offers *Post it on GitHub instead?*: a public issue opens with the description filled in, and File Explorer shows the zip to drag into it (that needs a free GitHub account).
- **A copy stays with you.** Every report zip is kept in `%LOCALAPPDATA%\Soulbrandt Save Editor\Reports\bug-report-<date_time>.zip`.
- **What the report holds:**
  - `report.txt`: the summary and description; the editor, Soulbrandt, Windows and .NET versions; display scaling; the list of unsaved changes; error details;
  - the open character's save file(s) as they are on disk, the character with your unsaved edits (if any) and its newest backup;
  - the editor's error log and settings, and Soulbrandt's latest log (`des.log`).
- **Private details taken out.** Every text file has the Windows user name, the PC name and user folders (OneDrive included) removed. `names.json` and `gamedata.json` are never included. A character file holds only that character, its name included.
- **Error log.** A new `errors.log` in `%LOCALAPPDATA%\Soulbrandt Save Editor` records every error message the editor shows and any unexpected error, with the time (about the last 128 KB is kept).
- **Unexpected errors.** Instead of the Windows crash box, the editor says *Something went wrong* with the message and offers to report it; *Yes* opens the reporter with the error details included. An error that keeps repeating is offered for a report only once. If the editor acts strangely afterwards, close and reopen it.

## Help menu

- **Help > Request a feature...** opens a new GitHub issue with the title started as "Feature request: ". It and *Report a bug...* replace the old *Report a problem...* item.

## Still not supported

- **Encrypted PS3 saves** (the files a real PS3 writes, with `PARAM.PFD`) can't be read, and the editor can't encrypt a save for a PS3. Decrypted PS3 saves work; to use one on a PS3 again it must be re-encrypted with another tool.
- **Other regions** than the USA version are untested.
