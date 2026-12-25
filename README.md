<div align="center">

# MadarSW — AI-Friendly SolidWorks CLI

**Ultra-compact C# CLI for inspecting, checking, diffing, building, and exporting SolidWorks parts & assemblies with minimal AI token usage.**

![Status](https://img.shields.io/badge/Status-Active%20Development-orange?style=for-the-badge)
![Language](https://img.shields.io/badge/Language-C%23-0ea5e9?style=for-the-badge)
![License](https://img.shields.io/badge/License-MIT-22c55e?style=for-the-badge)
![Stars](https://img.shields.io/github/stars/AmjadMechatronix/madar-solidworks-cli?style=for-the-badge&color=facc15)
![Last Commit](https://img.shields.io/github/last-commit/AmjadMechatronix/madar-solidworks-cli?style=for-the-badge&color=6366f1)

</div>

---

## Preview

![MadarSW CLI compact SolidWorks inspection output](docs/media/cli-preview.png)
*MadarSW CLI compact SolidWorks inspection output*

## Key Features

- **Token-minimal output**: Prints concise engineering summaries (`brief`, `dims`, `find`, `check`, `measure`, `bom`, `clash`, `diff`) and writes full JSON/CSV details to disk.
- **Safe CAD generation**: `make`, `setdim`, `export`, and `shot` never overwrite existing files — every output is written to a new file.
- **Isolated SolidWorks session**: Runs in its own hidden background SolidWorks instance and detaches automatically if a user opens a file inside it.
- **AI-ready workflow**: Includes a ready-to-use `skill/SKILL.md` instruction file for coding agents plus a built-in `savings` tracker.

## Quick Start

```powershell
# 1. Build msw.exe from source (requires SolidWorks installed)
.\build.ps1

# 2. Install locally (no admin rights required)
.\install.cmd

# 3. Inspect any part or assembly in a few lines
msw brief path\to\Part.SLDPRT
msw clash path\to\Assembly.SLDASM
msw savings
```

## Project Structure

```text
madar-solidworks-cli/
├── .gitignore
├── build.ps1
├── docs/
  ├── media/
    ├── cli-preview.png
  ├── README.ar.md
├── examples/
  ├── flange.txt
  ├── sensor_plate.txt
├── install.cmd
├── install.ps1
├── LICENSE
├── README.md
├── skill/
  ├── SKILL.md
├── src/
  ├── Core.cs
  ├── Read.cs
  ├── Write.cs
├── uninstall.cmd
├── uninstall.ps1
```

## Roadmap

> This repository is **actively developed in public** — milestones below track completed work and upcoming engineering goals.

- [x] Core COM bridge & isolated background SolidWorks session manager
- [x] Read/inspect commands (`brief`, `dims`, `find`, `check`, `measure`, `bom`, `clash`, `diff`)
- [x] Write/build commands (`make`, `setdim`, `export`, `shot`)
- [x] AI agent skill integration (`skill/SKILL.md`)
- [ ] Verify PDF/DXF drawing export command
- [ ] Test `--pid` session attachment mode
- [ ] Add GitHub Releases automated binary packaging

## نبذة بالعربية

أداة سطر أوامر بلغة C# لقراءة وفحص ومقارنة وبناء وتصدير ملفات SolidWorks بردود مختصرة جدًا مناسبة للعمل مع وكلاء الذكاء الاصطناعي.

راجع الدليل العربي الكامل داخل: [docs/README.ar.md](docs/README.ar.md)

---

### Author

**Amjad Alolofi (AmjadMechatronix)** — Mechatronics & Industrial Automation Engineer  
GitHub: [@AmjadMechatronix](https://github.com/AmjadMechatronix)

*If this project helped you or inspired your engineering work, consider giving it a ⭐!*
