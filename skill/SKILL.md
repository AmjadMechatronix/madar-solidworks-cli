---
name: madar-solidworks
description: Short-answer SOLIDWORKS tools (msw.exe) for reading, checking, comparing, building and exporting .SLDPRT, .SLDASM and .SLDDRW files on this PC. Use for any SolidWorks or CAD task in the Madar project (سولد ووركس, تصميم قطعة, تداخل, أبعاد, فحص تجميعة, BOM, تصدير STEP) before writing any C# or macro code.
---

# MadarSW

Tool: `"{{EXE}}"` (written `msw` below). Run it instead of writing new C#; it prints a few lines and keeps the full text in a file.

## Order of work
1. `msw brief <file>` first. Usually this is enough.
2. Need one thing? `msw find <file> <text>` or `msw dims <file> <text>`, never the whole list.
3. Only if a detail is missing, search the `[full: ...]` file with Grep. Do not read it whole, and do not use `--full` by default.
4. Changed something? `msw check <newfile>`, then `msw diff <old> <new>`. For an assembly also `msw clash <asm> <part-name>`.

Repeated reads of unchanged files come from a cache and do not need SOLIDWORKS.

## Commands
| Need | Command |
|---|---|
| Overview | `brief <file>` |
| Dimensions, optional text filter | `dims <file> [text]` |
| Feature, dimension or component by name | `find <file> <text>` |
| Rebuild errors, missing references, loose sketches or parts | `check <file>` |
| Size, mass, centre of gravity | `measure <file>` |
| Parts list | `bom <asm> [new.csv]` |
| Interference (static position only) | `clash <asm> [part-name]` |
| Differences between two versions | `diff <A> <B>` |
| New part from a recipe | `make <recipe.txt> <new.sldprt>` (`msw recipe` lists the steps) |
| Changed copy of a part | `setdim <part> <new.sldprt> D1@Sketch1=8 ...` |
| Export | `export <file> <new.step/.x_t/.stl/.pdf/.dxf>` |
| Picture | `shot <file> <new.png> [iso/front/top/right]` |
| Which SOLIDWORKS sessions are open | `sessions` |
| Close the tool's own session when finished | `stop` |

## Rules
- The tool reads the version saved on disk. Changes not yet saved in the user's window are not seen; say so when it matters.
- It works in its own background SOLIDWORKS. First start can take 1-3 minutes on a busy PC, so run the first command in the background. Other agents and the user have their own sessions: never close those. `--pid N` uses an open one; ask first.
- Outputs are always new names. Follow `ابدأ هنا.txt` for names and folders (example `MDR-CAP-001-Spindle.SLDPRT`).
- `clash` = 0 proves only the current position. Moving parts need other positions checked too.
- In a recipe, work out the volume by hand and add `expect`, so a wrong model fails instead of being saved.
- Recipes cover plates, discs, stepped hubs, holes, slots and hole patterns. For sweeps, lofts, sheet metal or mates, write C# from the project's existing examples.
- `msw savings` reports measured output savings. Quote that number only, not an estimate.
