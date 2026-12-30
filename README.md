# Presenter

**Presenter** is a Windows desktop presentation application built with .NET and WinUI 3 for projecting Scripture and Song lyrics to stage displays, secondary screens, and live-stream overlays over a local network.

## Download Installer

- [Download Presenter v1.0.2 Windows Setup Installer (x64)](https://codeberg.org/thruqe/Presenter/releases/download/v1.0.2/Presenter-1.0.2-Setup.exe) — Self-contained Windows 10/11 (x64) installer with Start Menu and optional Desktop shortcuts.

## Overview

Presenter is designed around a multi-tab workspace with a top tab bar for switching between views and a second navigation bar for File, Edit, View, Connect, Help, theme switching, support, and settings.

## Core Features

### Scripture Tab
The Scripture tab provides fast access to public-domain Bible translations stored locally in SQLite databases, including the King James Version (KJV), American Standard Version (ASV), and Bible in Basic English (BBE). An auto-complete search bar supports both keyword searches and direct verse or chapter jumps using either colons or spaces, as well as numbered books such as 1 John or 2 Timothy, with arrow-key and Enter navigation. Selecting a verse immediately sends it to the live Scripture output and updates the side preview. Right-clicking any verse opens a context menu to copy the formatted verse or its text alone.

### Songs Tab
The Songs tab organizes your song library in a searchable left-hand list backed by a local SQLite database. Selecting a song displays its lyric sections—such as verses, choruses, and bridges—as clickable cards. Clicking any section sends it directly to the live Songs output and updates the top-right mini stage preview. Right-clicking a song opens an editor modal where you can modify lyrics and choose between two output modes: Normal full-screen projection or a transparent Lower Third overlay with center-aligned text.

### Universal Previewer
The Preview tab acts as a universal 16:9 stage monitor. It can automatically follow whichever output channel—Scripture or Songs—was updated most recently, or be switched manually to inspect either output at any time, with a quick option to clear the active display.

### Local-Network Output & Connect
Presenter runs a built-in local-network HTTP and Server-Sent Events service that serves two live browser routes:

- **Scripture Output:** A responsive Full HD stage display that defaults to a transparent, colorless background with crisp white typography. Through Settings, you can customize the output font, switch between automatic viewport-fitting text sizing or a custom size, and optionally apply a solid color, image, or looping video background.
- **Songs Output:** A dedicated responsive display supporting both full-screen lyrics and transparent lower-third overlays for live-streaming software and external monitors.

Through the Connect menu, Presenter generates a shareable local-network address with a one-click copy button and a scannable QR code so phones, tablets, or secondary computers on the same network can open the live output instantly.

## Credits & Licensing

Presenter is developed by **thruqe** at **thruqelabs** and is licensed under the **MIT License**. Bundled public-domain Bible texts (KJV, ASV, BBE) are sourced from the open-source `scrollmapper/bible_databases` collection.
