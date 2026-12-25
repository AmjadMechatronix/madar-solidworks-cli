# MadarSW (msw)

A small C# command-line tool for reading, checking, and exporting SolidWorks parts and assemblies without opening the full GUI every time.

Opening SolidWorks just to check mass, dimensions, BOM, or interference between two parts gets slow quickly. `msw.exe` talks to its own hidden SolidWorks session through the Running Object Table (`SolidWorks_PID_<pid>`), prints a few lines to stdout, and saves the full output to disk.

Status: work in progress. I use it daily on conveyor and bottling-line assemblies.

![msw terminal output](docs/media/cli-preview.png)

## Commands

| Command | What it does |
| --- | --- |
| `msw brief <file>` | Short summary of a part or assembly (counts, mass, bounding box) |
| `msw dims <file> [filter]` | Lists sketch/feature dimensions, optionally filtered by name |
| `msw find <file> <text>` | Finds where a feature, dimension, or component sits |
| `msw check <file>` | Rebuild errors, missing references, under-defined sketches |
| `msw measure <file>` | Bounding box, mass, center of mass |
| `msw bom <assembly> [out.csv]` | Exports bill of materials |
| `msw clash <assembly> [part]` | Static interference check in the current position |
| `msw diff <file1> <file2>` | Compares two versions of a part or assembly |
| `msw make <recipe.txt> <new.sldprt>` | Builds a part from a simple text recipe (see `examples/`) |
| `msw setdim <src> <new.sldprt> D1@Sketch1=8` | Saves a copy with updated dimensions |
| `msw export <file> <new.step>` | Exports to STEP (or other supported format) |
| `msw shot <file> <new.png>` | Renders a quick PNG snapshot |
| `msw sessions` / `msw stop` | Lists open SolidWorks processes / closes the worker session only |

## Safety notes

- Never saves over an existing file. Every write command expects a new output path.
- Reads the last saved version on disk, so unsaved edits in your open window are ignored.
- Tracks the worker process by PID and start time in `%USERPROFILE%\MadarSW\worker.txt`. If you open a file inside that worker window, it detaches and starts a fresh one next time.

## Build and install

Requirements: Windows with SolidWorks installed (uses the built-in .NET Framework `csc.exe`, no Visual Studio needed).

```powershell
.\build.ps1
.\install.cmd
```

This copies `msw.exe` to `%USERPROFILE%\MadarSW\msw.exe` without requiring admin rights. Run `.\uninstall.cmd` to remove it.

## Still to test / TODO

- Drawing export to PDF and DXF
- Attaching to an existing session with `--pid`
- Prebuilt binaries under GitHub Releases

## بالعربية

أداة سطر أوامر خفيفة بلغة C# لقراءة وفحص وتصدير ملفات SolidWorks بدون فتح الواجهة الكاملة في كل مرة.

تشتغل في جلسة SolidWorks خلفية خاصة بها، وتكتب أسطر مختصرة في الطرفية وتحفظ التفاصيل في ملف منفصل، وما تحفظ فوق أي ملف أصلي أبدًا. التثبيت بالنقر مرتين على `install.cmd` (بعد البناء بـ `build.ps1`) ولا يحتاج صلاحيات مدير.
