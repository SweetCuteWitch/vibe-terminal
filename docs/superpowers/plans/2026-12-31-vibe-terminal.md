# Vibe Terminal Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Лёгкий Windows-терминал для работы с Claude Code во многих проектах: проект = цветная вкладка, несколько терминалов на проект, сохранение проектов между запусками, монитор ресурсов.

**Architecture:** WPF-приложение на .NET 10. Отрисовка терминала — `TerminalControl` из `CI.Microsoft.Terminal.Wpf` (движок Windows Terminal, это `HwndHost` с нативным окном). Шелл запускается через ConPTY (`CreatePseudoConsole`) в общем Job Object. Вся логика без UI (хранение, список проектов, индикаторы активности, горячие клавиши, статистика процессов) лежит в библиотеке `VibeTerminal.Core` и покрыта xUnit-тестами. WPF-слой тонкий.

**Tech Stack:** .NET 10 SDK, WPF, C# 13, `CI.Microsoft.Terminal.Wpf` 1.25.260303002, xUnit, System.Text.Json, P/Invoke (kernel32, ntdll не нужен — Toolhelp32 достаточно).

**Spec:** `docs/superpowers/specs/2026-12-31-vibe-terminal-design.md`

## Global Constraints

- Только Windows 10/11, x64. `TargetFramework`: `net10.0-windows` (Core и тесты — тоже `net10.0-windows`, т.к. P/Invoke в kernel32).
- Пакет движка: ровно `CI.Microsoft.Terminal.Wpf` версии `1.25.260303002` (проверен: DLL подписаны Microsoft Corporation, подпись Valid, скриптов/targets нет). Обновление версии — только с повторной проверкой подписи.
- Данные: `%APPDATA%\VibeTerminal\projects.json`, `%APPDATA%\VibeTerminal\settings.json`. Запись атомарная: `*.tmp` → `File.Replace` с `*.bak`.
- Папка по умолчанию для `Ctrl+N`: `%USERPROFILE%`.
- Шелл: `auto` = `pwsh.exe` из PATH, иначе `%SystemRoot%\System32\WindowsPowerShell\v1.0\powershell.exe`.
- Индикатор «затих»: 3 секунды без вывода после вывода, либо BEL (`\a`).
- Монитор: обновление раз в 2 с, только пока окно не свёрнуто; график CPU — 30 точек (60 с).
- Буфер прокрутки 10 000 строк (если `TerminalControl` не даёт настроить — оставить его значение по умолчанию и записать это в README).
- Шрифт `Cascadia Mono` 11 pt, фолбэк `Consolas`. Тёмная тема.
- Цель по памяти: `VibeTerminal.exe` ≤ ~100 МБ при 5 проектах (мягкая).
- Один экземпляр приложения (именованный mutex `VibeTerminal.SingleInstance`); второй запуск активирует окно первого и выходит — иначе два экземпляра затирают `projects.json` друг другу. *(решение Claude при планировании)*

## Review Focus

1. **Кириллица и пробелы в путях** (`D:\cugop\pet-projects\твикс`, `web preview`) — проект сохраняется/читается без искажений, шелл стартует в этой папке, имя вкладки показывается правильно. Тест: Task 2 `Roundtrip_preserves_cyrillic_and_spaces`; Task 1 `Starts_in_working_directory_with_cyrillic`.
2. **Папку проекта удалили/переименовали между запусками** — приложение не падает, вкладка приглушена с сообщением. Тест: Task 3 `Missing_folder_is_flagged`; ручная проверка в Task 7.
3. **Битый или пустой `projects.json`** (сбой при записи, ручная правка) — берётся `.bak`, а если и он битый — пустой список, без падения. Тесты: Task 2.
4. **Закрытие/падение приложения при работающем claude** — дочерние процессы не остаются сиротами. Тест: Task 1 `Dispose_kills_process_tree`.
5. **Фоновая вкладка с потоком вывода** (сборка, `npm install`, логи игры) — UI не подвисает, индикатор работает. Ручная проверка в Task 6: в фоне `1..300000 | % { $_ }`, переключение `Ctrl+1/2` остаётся мгновенным.

---

## File Structure

```
VibeTerminal.sln
src/VibeTerminal.Core/                     (classlib, net10.0-windows)
  Storage/AtomicJsonFile.cs                 атомарное чтение/запись JSON с .bak
  Storage/AppSettings.cs                    record настроек + SettingsStore
  Projects/ProjectEntry.cs                  record проекта
  Projects/ProjectList.cs                   список проектов, стек закрытых, порядок
  Projects/ProjectStore.cs                  загрузка/сохранение ProjectsFile
  Terminal/NativeMethods.cs                 P/Invoke ConPTY, процессы, Job Object
  Terminal/ConPtySession.cs                 процесс шелла в псевдоконсоли
  Terminal/ShellResolver.cs                 выбор шелла
  Claude/*                                  статус Claude по хукам, установщик хуков, pipe-сервер
src/VibeTerminal.Hook/                     (console exe) пересылает события хуков в приложение
  Input/AppCommand.cs, Input/HotkeyMap.cs   сочетание → команда
  Monitor/ProcessSnapshot.cs                Toolhelp32: pid/parent/имя
  Monitor/ProcessTree.cs                    потомки, агрегирование
  Monitor/SystemStats.cs                    CPU/RAM системы и процессов
src/VibeTerminal/                          (WPF exe, net10.0-windows)
  App.xaml(.cs)                             single instance, загрузка данных
  MainWindow.xaml(.cs)                      вкладки, хост терминалов, статус-бар
  Terminal/ConPtyConnection.cs              ITerminalConnection поверх ConPtySession
  Terminal/TerminalSession.cs               TerminalControl + соединение + трекер
  Shell/ProjectTab.cs                       вкладка проекта (INotifyPropertyChanged)
  Shell/HotkeyHook.cs                       перехват клавиш до HwndHost
  Shell/TabColors.cs                        палитра
  Monitor/ResourceMonitor.cs                таймер + данные для статус-бара
  SettingsWindow.xaml(.cs)
tests/VibeTerminal.Core.Tests/             (xUnit, net10.0-windows)
README.md
```

---

### Task 1: Каркас решения и проверка движка (GATE)

**Files:**
- Create: `VibeTerminal.sln`, `src/VibeTerminal.Core/VibeTerminal.Core.csproj`, `src/VibeTerminal/VibeTerminal.csproj`, `tests/VibeTerminal.Core.Tests/VibeTerminal.Core.Tests.csproj`, `.gitignore` (стандартный dotnet)
- Create: `src/VibeTerminal.Core/Terminal/NativeMethods.cs`, `src/VibeTerminal.Core/Terminal/ConPtySession.cs`
- Create: `src/VibeTerminal/Terminal/ConPtyConnection.cs`, `src/VibeTerminal/App.xaml(.cs)`, `src/VibeTerminal/MainWindow.xaml(.cs)` (временный: один `TerminalControl` на всё окно)
- Test: `tests/VibeTerminal.Core.Tests/ConPtySessionTests.cs`

**Interfaces:**
- Produces:
  - `sealed class ConPtySession : IDisposable`
    - `static ConPtySession Start(string commandLine, string workingDirectory, short cols, short rows)`
    - `event Action<string>? Output` (UTF-8 декодируется потоково через `Decoder`, чтобы не рвать многобайтные символы на границе буфера; событие на фоновом потоке)
    - `event Action<int>? Exited` (код выхода)
    - `void Write(string input)`, `void Resize(short cols, short rows)`, `int ProcessId { get; }`, `bool HasExited { get; }`
    - `Dispose()` закрывает псевдоконсоль и убивает дерево процессов.
    - Все процессы добавляются в один статический Job Object с `JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE` (живёт до конца процесса приложения).
  - `sealed class ConPtyConnection : Microsoft.Terminal.Wpf.ITerminalConnection` — `Start()` запускает сессию, `WriteInput` → `Write`, `Resize(uint rows, uint cols)` → `Resize`, `TerminalOutput` поднимается из `Output`. Конструктор: `ConPtyConnection(string commandLine, string workingDirectory)`; свойство `ConPtySession? Session`.

- [ ] **Step 1: Создать решение и проекты**

```bash
dotnet new sln -n VibeTerminal
dotnet new classlib -n VibeTerminal.Core -o src/VibeTerminal.Core -f net10.0
dotnet new wpf -n VibeTerminal -o src/VibeTerminal -f net10.0
dotnet new xunit -n VibeTerminal.Core.Tests -o tests/VibeTerminal.Core.Tests -f net10.0
dotnet sln add src/VibeTerminal.Core src/VibeTerminal tests/VibeTerminal.Core.Tests
dotnet add src/VibeTerminal reference src/VibeTerminal.Core
dotnet add tests/VibeTerminal.Core.Tests reference src/VibeTerminal.Core
dotnet add src/VibeTerminal package CI.Microsoft.Terminal.Wpf --version 1.25.260303002
```

Поменять `TargetFramework` у Core и тестов на `net10.0-windows`; у всех `<Nullable>enable</Nullable>`, `<AllowUnsafeBlocks>true</AllowUnsafeBlocks>` в Core; у WPF `<RuntimeIdentifier>win-x64</RuntimeIdentifier>`.

- [ ] **Step 2: Написать падающие тесты**

```csharp
[Fact] public async Task Echo_output_is_received()
{   // cmd /c echo hello-vt → Output содержит "hello-vt", затем Exited(0) в течение 10 с
}
[Fact] public async Task Starts_in_working_directory_with_cyrillic()
{   // создать temp-папку "проект тест", Start("cmd /c cd", dir) → Output содержит полный путь
}
[Fact] public async Task Dispose_kills_process_tree()
{   // Start("cmd /c ping -n 30 127.0.0.1 && echo done", ...), дождаться первого вывода;
    // p = Process.GetProcessById(session.ProcessId); Dispose(); p.WaitForExit(3000) == true
}
```

Вывод ConPTY содержит VT-последовательности — проверять `Contains`, не равенство.

- [ ] **Step 3: Запустить — FAIL** (`dotnet test` → ошибки компиляции: нет `ConPtySession`).

- [ ] **Step 4: Реализовать `NativeMethods`, `ConPtySession`**

Схема ConPTY стандартная (CreatePipe ×2 → `CreatePseudoConsole` → `InitializeProcThreadAttributeList` + `PROC_THREAD_ATTRIBUTE_PSEUDOCONSOLE` → `CreateProcessW` с `EXTENDED_STARTUPINFO_PRESENT | CREATE_UNICODE_ENVIRONMENT`, `lpCurrentDirectory = workingDirectory`) → `AssignProcessToJobObject`. Чтение — отдельный поток `FileStream` по выходному пайпу, буфер 16 КБ. Ожидание выхода — `WaitForSingleObject` на отдельном потоке или `RegisteredWaitHandle`. При `ClosePseudoConsole` на Windows 11 сначала закрыть входной пайп, чтобы не было дедлока.

- [ ] **Step 5: `dotnet test` → PASS (3 теста).**

- [ ] **Step 6: Временное окно**

`MainWindow`: единственный `TerminalControl` (`AutoResize = true`), `Connection = new ConPtyConnection(shell, @"D:\cugop\pet-projects\tetris")`, где `shell` пока жёстко `pwsh.exe`, если есть, иначе `powershell.exe`. Тема — `SetTheme(theme, "Cascadia Mono", 11, background)`, палитра Campbell, фон `#0C0C0C`.

- [ ] **Step 7: GATE — ручная проверка с пользователем / в приложении**

`dotnet run --project src/VibeTerminal`. Критерии (все обязательны):
1. Приглашение PowerShell в нужной папке, цвета есть.
2. `claude` запускается, интерфейс рисуется без артефактов, спиннер анимируется, ресайз окна перерисовывает корректно.
3. В поле ввода Claude: `Shift+Enter` — перенос строки, `Esc` — прерывание, стрелки, `Ctrl+C` — прерывание при отсутствии выделения.
4. Ввод и вывод кириллицы (`echo привет`, и в Claude).
5. Выделение мышью работает; `GetSelectedText()` возвращает текст (вставка `Ctrl+V` сделана в Task 6 — здесь проверить хотя бы ПКМ/контекст по умолчанию, если есть).
6. Память процесса в Диспетчере задач записать в README (базовая точка).

Если `Shift+Enter` не доходит — попробовать включить win32-input-mode (это делает ConPTY по запросу приложения; проверить, что ввод `TerminalControl` его поддерживает). Если 2 или 3 не проходят — **остановиться**, доложить пользователю, обсудить переход на WebView2 + xterm.js. Дальше не идти.

- [ ] **Step 8: Commit** — `git add -A && git commit -m "feat: solution skeleton, ConPTY session, engine spike"`

---

### Task 2: Хранение (настройки, проекты) и выбор шелла

**Files:**
- Create: `src/VibeTerminal.Core/Storage/AtomicJsonFile.cs`, `Storage/AppSettings.cs`, `Projects/ProjectEntry.cs`, `Projects/ProjectStore.cs`, `Terminal/ShellResolver.cs`
- Test: `tests/VibeTerminal.Core.Tests/StorageTests.cs`, `ShellResolverTests.cs`

**Interfaces:**
- Produces:
  - `static class AtomicJsonFile { static T? Read<T>(string path); static void Write<T>(string path, T value); }` — `Read` пробует `path`, при отсутствии/ошибке парсинга — `path + ".bak"`, иначе `default`. `Write` создаёт каталог, пишет `path + ".tmp"`, затем `File.Replace(tmp, path, path + ".bak")` (если `path` ещё нет — `File.Move`). JSON: `JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }` (кириллица читаема в файле).
  - `sealed record ProjectEntry(string Path, string Name, string? Color)`; `Color` — hex `#RRGGBB` или `null`. Порядок = порядок в списке.
  - `sealed record WindowPlacement(double Left, double Top, double Width, double Height, bool Maximized)`
  - `sealed record ProjectsFile(List<ProjectEntry> Projects, int ActiveIndex, WindowPlacement? Window)`
  - `sealed class ProjectStore(string path) { ProjectsFile Load(); void Save(ProjectsFile file); static string DefaultPath { get; } }` — `Load` при `null` возвращает пустой `ProjectsFile([], -1, null)`.
  - `sealed record AppSettings(string DefaultFolder, string Shell, bool Notifications = true)`; `Shell` ∈ `"auto" | "pwsh" | "powershell" | <полный путь>`. `static AppSettings Default` = (`%USERPROFILE%`, `"auto"`, `true`).
  - `sealed class SettingsStore(string path) { AppSettings Load(); void Save(AppSettings s); static string DefaultPath { get; } }`
  - `static class ShellResolver { static string Resolve(string setting, Func<string, bool> fileExists, Func<string?> findPwshOnPath); }` → командная строка шелла. Перегрузка `Resolve(string setting)` с реальными зависимостями.

- [ ] **Step 1: Падающие тесты**

```csharp
Roundtrip_preserves_cyrillic_and_spaces   // Save/Load ProjectEntry(@"D:\cugop\pet-projects\твикс", "твикс", "#E06C75") и @"D:\x\web preview"
Missing_file_returns_empty                // Load() → Projects.Count == 0, ActiveIndex == -1
Corrupt_file_falls_back_to_bak           // Save A, Save B (A уходит в .bak), записать "{garbage" в основной файл → Load() == A (из .bak)
Corrupt_file_and_bak_returns_empty        // оба файла мусор → пустой, без исключения
Settings_default_when_missing             // SettingsStore.Load() == AppSettings.Default
Shell_auto_prefers_pwsh                   // findPwsh → @"C:\pwsh\pwsh.exe" ⇒ результат содержит "pwsh.exe"
Shell_auto_falls_back_to_windows_powershell // findPwsh → null ⇒ результат оканчивается на @"WindowsPowerShell\v1.0\powershell.exe"
Shell_custom_path_used_when_exists        // setting = @"C:\tools\nu.exe", fileExists → true ⇒ тот же путь
Shell_custom_missing_falls_back_to_auto
```

Все тесты пишут во временную папку, не в `%APPDATA%`.

- [ ] **Step 2: `dotnet test` → FAIL.**
- [ ] **Step 3: Реализовать по интерфейсам выше.** Путь с пробелами в командной строке шелла оборачивается в кавычки.
- [ ] **Step 4: `dotnet test` → PASS.**
- [ ] **Step 5: Commit** — `feat: atomic json storage, project/settings stores, shell resolver`

---

### Task 3: Модель списка проектов

**Files:**
- Create: `src/VibeTerminal.Core/Projects/ProjectList.cs`
- Test: `tests/VibeTerminal.Core.Tests/ProjectListTests.cs`

**Interfaces:**
- Consumes: `ProjectEntry` (Task 2).
- Produces: `sealed class ProjectList`
  - `ProjectList(IEnumerable<ProjectEntry> initial, Func<string, bool> directoryExists)`
  - `IReadOnlyList<ProjectEntry> Items`, `event Action? Changed`
  - `(int Index, bool Added) AddOrFind(string folderPath)` — нормализует путь (`Path.GetFullPath`, без завершающего `\`), сравнение без учёта регистра; имя = `new DirectoryInfo(path).Name` (для корня диска — `"C:"`).
  - `ProjectEntry CloseAt(int index)` — удаляет, кладёт `(entry, index)` в стек закрытых.
  - `int? ReopenLast()` — достаёт из стека, вставляет на прежний индекс (обрезанный до `Count`), возвращает индекс; если такой путь уже открыт — возвращает его индекс без дубля; пустой стек → `null`.
  - `void Move(int from, int to)`, `void Rename(int index, string name)` (пустое имя → имя папки), `void SetColor(int index, string? color)`
  - `bool FolderExists(int index)`

- [ ] **Step 1: Падающие тесты**

```csharp
Add_uses_folder_name                      // AddOrFind(@"D:\games\tetris\") → Name "tetris", Added true
Add_existing_path_returns_same_index      // повторно @"d:\GAMES\tetris" → тот же Index, Added false, Count не изменился
Close_then_reopen_restores_position_and_color // 3 проекта, SetColor(1,"#61AFEF"), CloseAt(1), ReopenLast() == 1, Items[1].Color == "#61AFEF"
Reopen_is_lifo                            // закрыть 0, потом ещё 0 → ReopenLast возвращает сначала второй закрытый
Reopen_empty_returns_null
Move_reorders                             // [a,b,c] Move(0,2) → [b,c,a]
Rename_empty_restores_folder_name
Missing_folder_is_flagged                 // directoryExists = p => false ⇒ FolderExists(0) == false
Changed_raised_on_each_mutation
```

- [ ] **Step 2: FAIL.** - [ ] **Step 3: Реализовать.** - [ ] **Step 4: PASS.**
- [ ] **Step 5: Commit** — `feat: project list model with reopen stack`

---

### Task 4: Статус Claude и карта горячих клавиш

> Переписано после нового требования пользователя: статус берётся из хуков Claude Code, эвристики по выводу нет.

**Files:**
- Create: `src/VibeTerminal.Core/Claude/ClaudeStatus.cs`, `src/VibeTerminal.Core/Claude/HookEvent.cs`, `src/VibeTerminal.Core/Input/AppCommand.cs`, `src/VibeTerminal.Core/Input/HotkeyMap.cs`
- Test: `tests/VibeTerminal.Core.Tests/ClaudeStatusTrackerTests.cs`, `HookEventTests.cs`, `HotkeyMapTests.cs`

**Interfaces:**
- Produces:
  - `enum ClaudeStatus { None, Working, Attention }`
  - `sealed record HookEvent(string Session, string Event, string? AgentId, string? NotificationType)`; `static HookEvent? HookEvent.Parse(string line)` — строка JSON `{"session":..,"event":..,"agent_id":..,"notification_type":..}` (формат, который шлёт `VibeTerminal.Hook.exe`, Task 4b); мусор → `null`.
  - `sealed class ClaudeStatusTracker`
    - `void Apply(HookEvent e)`: `UserPromptSubmit` → основной агент работает, ожидание снято; `SubagentStart` → добавить `AgentId` в множество; `SubagentStop` → удалить; `Stop` → основной агент не работает; `Notification` → «ждёт» (флаг `Waiting`); `SessionEnd` → полный сброс в `None`.
    - `void OnUserInput()` — если `Waiting`: снять флаг; если основной агент был в работе — снова `Working`.
    - `void Reset()` — как `SessionEnd` (вызывается, когда у шелла не осталось дочерних процессов).
    - `bool IsViewed { get; set; }` — установка `true` снимает «закончил» (не «ждёт»).
    - `ClaudeStatus Status` — `Working`, если (основной работает И не `Waiting`) ИЛИ есть субагенты; иначе `Attention`, если `Waiting` или есть непросмотренное «закончил»; иначе `None`. «Закончил» ставится при переходе `Working` → не-`Working`, только если `!IsViewed`.
    - `event Action<ClaudeStatus, ClaudeStatus>? StatusChanged` (old, new); `bool WaitingForPermission` (для текста уведомления).
  - `static ClaudeStatus ClaudeStatusTracker.Combine(IEnumerable<ClaudeStatus>)` — `Working` > `Attention` > `None`.
  - `enum AppCommand { None, SwitchProject1…SwitchProject9 (последовательно), NewProject, CloseProject, ReopenProject, NewTerminal, CloseTerminal, NextTerminal, PrevTerminal, OpenSettings, Copy, Paste }`
  - `static class HotkeyMap { static AppCommand Resolve(int virtualKey, bool ctrl, bool shift, bool alt, bool hasSelection); }`
    - Ctrl+`'1'..'9'` (0x31–0x39, также NumPad 0x61–0x69) → SwitchProjectN; Ctrl+N (0x4E) → NewProject; Ctrl+Shift+W (0x57) → CloseProject; Ctrl+Shift+T (0x54) → ReopenProject; Ctrl+Shift+N → NewTerminal; Ctrl+W → CloseTerminal; Ctrl+Tab (0x09) → NextTerminal; Ctrl+Shift+Tab → PrevTerminal; Ctrl+`,` (0xBC) → OpenSettings; Ctrl+C (0x43) → `Copy` только если `hasSelection`, иначе `None`; Ctrl+V (0x56) → Paste. Любое сочетание с Alt → `None`. Всё остальное → `None`.

- [ ] **Step 1: Падающие тесты**

```csharp
// ClaudeStatusTracker
Prompt_submit_sets_working
Stop_when_not_viewed_sets_attention
Stop_when_viewed_sets_none
Subagents_keep_working_after_main_stop   // Prompt, SubagentStart(a1), Stop → Working; SubagentStop(a1) → Attention
Two_subagents_need_both_stops
Notification_sets_attention_and_input_resumes_working // Prompt, Notification → Attention, WaitingForPermission; OnUserInput → Working
Viewing_clears_finished_but_not_waiting
Session_end_resets_everything
StatusChanged_reports_old_and_new
Combine_prefers_working
// HookEvent
Parse_reads_fields / Parse_garbage_returns_null
// HotkeyMap
[Theory] Ctrl_digits_switch_projects; Ctrl_C_copies_only_with_selection; Ctrl_Shift_T_reopens; Ctrl_N_new_project;
Ctrl_Shift_N_new_terminal; Ctrl_W_closes_terminal; Ctrl_Shift_W_closes_project; Alt_combinations_pass_through; Plain_letters_pass_through
```

- [ ] **Step 2: FAIL.** - [ ] **Step 3: Реализовать.** - [ ] **Step 4: PASS.**
- [ ] **Step 5: Commit** — `feat: claude status tracker and hotkey map`

---

### Task 4b: Хуки Claude Code — помощник, установщик, канал в приложение

**Files:**
- Create: `src/VibeTerminal.Hook/VibeTerminal.Hook.csproj` (console, net10.0-windows, `InvariantGlobalization`, ссылка на Core не нужна), `src/VibeTerminal.Hook/Program.cs`
- Create: `src/VibeTerminal.Core/Claude/ClaudeHooksInstaller.cs`, `src/VibeTerminal.Core/Claude/HookPipeServer.cs`
- Modify: `src/VibeTerminal/VibeTerminal.csproj` — собирать Hook и копировать `VibeTerminal.Hook.exe` (+dll/runtimeconfig) рядом с `VibeTerminal.exe`.
- Test: `tests/VibeTerminal.Core.Tests/ClaudeHooksInstallerTests.cs`, `HookPipeTests.cs`

**Interfaces:**
- Produces:
  - Константы `HookEnv.SessionVar = "VIBE_TERMINAL_SESSION"`, `HookEnv.PipeVar = "VIBE_TERMINAL_PIPE"` (в Core, `Claude/HookEnv.cs`). Имя pipe: `vibeterminal-<pid приложения>`.
  - `VibeTerminal.Hook.exe`: читает stdin целиком; если нет `VIBE_TERMINAL_SESSION` или `VIBE_TERMINAL_PIPE` — выход 0; иначе из JSON берёт `hook_event_name`, `agent_id`, `notification_type`, шлёт одну строку `{"session":..,"event":..,"agent_id":..,"notification_type":..}\n` в pipe (connect timeout 200 мс); любые ошибки глотаются; всегда код 0.
  - `sealed class HookPipeServer : IDisposable` — `HookPipeServer(string pipeName)`; `event Action<HookEvent>? EventReceived` (фоновый поток); несколько одновременных клиентов (`NamedPipeServerStream.MaxAllowedServerInstances`, цикл accept).
  - `static class ClaudeHooksInstaller`
    - `static readonly string[] Events = ["UserPromptSubmit","SubagentStart","SubagentStop","Stop","Notification","SessionEnd"]`
    - `static string Install(string settingsPath, string hookExePath, DateTime now)` — читает JSON (`JsonNode`; файла нет → `{}`), делает копию `settingsPath + ".vibe-backup-" + now:yyyyMMdd-HHmmss` (если файл был), для каждого события удаляет из `hooks.<Event>` все группы, где есть команда со строкой `VibeTerminal.Hook`, и добавляет `{"hooks":[{"type":"command","command":"\"<hookExePath>\""}]}`; остальное не трогает; пишет атомарно; возвращает путь копии (или `""`).
    - `static void Uninstall(string settingsPath)` — убирает только наши группы; пустые массивы событий удаляет.
    - `static bool IsInstalled(string settingsPath, string hookExePath)` — для всех `Events` есть наша команда с этим путём.
    - `static string DefaultSettingsPath` = `%USERPROFILE%\.claude\settings.json`.

- [ ] **Step 1: Падающие тесты**

```csharp
Install_into_missing_file_creates_all_events
Install_preserves_foreign_hooks_and_keys      // в файле есть "model" и чужой Stop-хук → оба остаются, наш добавлен
Install_twice_does_not_duplicate              // повторная установка с новым путём → ровно одна наша группа на событие, путь новый
Install_makes_backup_when_file_exists
Uninstall_removes_only_ours
IsInstalled_false_when_path_differs
Pipe_roundtrip                                // HookPipeServer("vt-test-<guid>") + клиент пишет строку → EventReceived с теми же полями
Hook_exe_without_env_exits_zero_fast          // запуск собранного VibeTerminal.Hook.exe без переменных, stdin "{}" → код 0 за < 2 с
Hook_exe_forwards_event                       // с переменными на тестовый pipe, stdin {"hook_event_name":"Stop"} → сервер получил Event "Stop"
```

- [ ] **Step 2: FAIL.** - [ ] **Step 3: Реализовать.** - [ ] **Step 4: PASS.**
- [ ] **Step 5: Ручная проверка** (после Task 6): установить хуки на копию — нет, на реальный файл только через кнопку в приложении (Task 7).
- [ ] **Step 6: Commit** — `feat: claude code hooks helper, installer and pipe server`

---

### Task 5: Статистика процессов и системы

**Files:**
- Create: `src/VibeTerminal.Core/Monitor/ProcessSnapshot.cs`, `Monitor/ProcessTree.cs`, `Monitor/SystemStats.cs`
- Test: `tests/VibeTerminal.Core.Tests/ProcessTreeTests.cs`, `SystemStatsTests.cs`

**Interfaces:**
- Produces:
  - `readonly record struct ProcInfo(int Pid, int ParentPid, string Name)`
  - `static class ProcessSnapshot { static IReadOnlyList<ProcInfo> Take(); }` — `CreateToolhelp32Snapshot(TH32CS_SNAPPROCESS)`.
  - `static class ProcessTree`
    - `static IReadOnlySet<int> Descendants(IReadOnlyList<ProcInfo> all, int rootPid)` — включая сам root; защищён от циклов и переиспользования PID (потомок учитывается, только если он не «старше» — достаточно защиты от циклов через visited-set).
    - `static bool HasActiveChildren(IReadOnlyList<ProcInfo> all, int shellPid)` — есть потомок шелла, имя которого не `conhost.exe`/`OpenConsole.exe` (без учёта регистра).
  - `sealed class SystemStats`
    - `double SampleCpuPercent()` — `GetSystemTimes`, разница с предыдущим вызовом; первый вызов → `0`.
    - `(ulong UsedBytes, ulong TotalBytes) Memory()` — `GlobalMemoryStatusEx`.
    - `(ulong WorkingSetBytes, double CpuPercent) SampleProcesses(string key, IReadOnlySet<int> pids)` — сумма `PrivateUsage`/working set (`GetProcessMemoryInfo`, использовать Working Set — как в Диспетчере задач по умолчанию) и CPU по сумме `GetProcessTimes` относительно прошлого замера с тем же `key`, нормализованный на `Environment.ProcessorCount`. Недоступные процессы пропускаются.
  - `static class CpuMath { static double Percent(ulong idleDelta, ulong kernelDelta, ulong userDelta); }` (kernel включает idle) — для теста.

- [ ] **Step 1: Падающие тесты**

```csharp
Descendants_collects_whole_tree           // 1→2→3, 1→4, 5 отдельно ⇒ {1,2,3,4}
Descendants_survives_cycle                // 2→3, 3→2 ⇒ без зависания
HasActiveChildren_ignores_conhost         // shell 10 → conhost 11 ⇒ false; + node 12 (parent 10) ⇒ true
CpuMath_percent                           // idle 50, kernel 80 (вкл. idle), user 20 ⇒ 50.0
Memory_reports_nonzero_total              // реальный вызов: TotalBytes > 0, Used <= Total
SampleProcesses_current_process_has_working_set // pids = {Environment.ProcessId} ⇒ WorkingSetBytes > 0
```

- [ ] **Step 2: FAIL.** - [ ] **Step 3: Реализовать.** - [ ] **Step 4: PASS.**
- [ ] **Step 5: Commit** — `feat: process tree and system stats`

---

### Task 6: Главное окно — проекты, терминалы, горячие клавиши, сохранение

**Files:**
- Create: `src/VibeTerminal/Terminal/TerminalSession.cs`, `src/VibeTerminal/Shell/ProjectTab.cs`, `src/VibeTerminal/Shell/HotkeyHook.cs`
- Modify: `src/VibeTerminal/App.xaml.cs`, `src/VibeTerminal/MainWindow.xaml(.cs)` (заменить временное окно)

**Interfaces:**
- Consumes: `ConPtyConnection`, `ConPtySession` (Task 1); `ProjectStore`, `SettingsStore`, `ShellResolver` (Task 2); `ProjectList` (Task 3); `ClaudeStatusTracker`, `HotkeyMap`, `AppCommand` (Task 4); `HookPipeServer`, `HookEnv` (Task 4b); `ProcessSnapshot`, `ProcessTree.HasActiveChildren` (Task 5).
- Produces:
  - `sealed class TerminalSession : IDisposable` — `TerminalSession(string shellCommand, string workingDirectory, IReadOnlyDictionary<string,string> extraEnv)` (в env шелла: `VIBE_TERMINAL_SESSION=<Id>`, `VIBE_TERMINAL_PIPE=<pipe>`); `string Id` (guid); `TerminalControl Control`; `ClaudeStatusTracker Claude`; `ConPtySession? Pty`; `event Action? Exited`; `void Restart()`; `string Title` (`"1: pwsh"` и т.п., номер задаёт владелец).
  - `sealed class ProjectTab : INotifyPropertyChanged` — `ProjectEntry Entry`; `ObservableCollection<TerminalSession> Terminals`; `TerminalSession? ActiveTerminal`; `ClaudeStatus Status` (через `Combine`); `bool IsMissing`.
  - `sealed class HotkeyHook : IDisposable` — `HotkeyHook(Func<int vk, bool ctrl, bool shift, bool alt, bool handled> handler)`; подписка на `ComponentDispatcher.ThreadPreprocessMessage` для `WM_KEYDOWN`/`WM_SYSKEYDOWN` (нужно потому, что клавиши, адресованные нативному HWND терминала, не проходят через WPF `PreviewKeyDown`). Модификаторы — `GetKeyState`. Если `handled` — `handled = true` в событии.

- [ ] **Step 1: `App`** — single instance (mutex `VibeTerminal.SingleInstance`; второй экземпляр находит окно по заголовку `Vibe Terminal` и делает `SetForegroundWindow`, затем выходит); загрузка `SettingsStore`, `ProjectStore`; создание `MainWindow`.

- [ ] **Step 2: `MainWindow` — разметка**

Строки Grid: полоса вкладок проектов (ItemsControl по `ProjectTab`, у каждой вкладки слева цветная полоса 4 px цвета `Entry.Color`, иконка статуса **слева** от имени (`Working` — анимированный зелёный кружок-спиннер `#98C379`, `Attention` — `◆` жёлтый `#E5C07B`, `None` — пусто), имя, кнопка `[+]` справа и шестерёнка); полоса терминалов проекта (видна при `Terminals.Count > 1`, кнопки `"1: pwsh"`, `[+]`); область терминала — `Grid`, в который добавлены `Control` всех `TerminalSession` всех проектов, видим только активный (`Visibility.Collapsed` у остальных — процессы и рендер-буферы живут); статус-бар (пустой, наполняется в Task 8). Тёмные цвета: фон окна `#1E1E1E`, вкладки `#2D2D2D`, активная `#0C0C0C`, текст `#D4D4D4`.

- [ ] **Step 3: Поведение**

- Старт: для каждого `ProjectEntry` создать `ProjectTab` с одним `TerminalSession` в папке проекта (если папки нет — `IsMissing`, сессию не создавать). Активировать `ActiveIndex`. Восстановить положение окна (если оно за пределами видимых экранов — по центру основного).
- Переключение проекта/терминала: показать его `Control`, `Claude.IsViewed = true` для него и `false` для прежнего, перевести фокус в `Control`.
- `HookPipeServer` (имя `vibeterminal-<pid>`) запускается в `App`; события маршрутизируются по `Session` к `TerminalSession.Claude.Apply` через `Dispatcher.BeginInvoke`. Любой ввод пользователя в терминал (`WriteInput`) → `Claude.OnUserInput()`. Раз в 2 с (тот же снимок процессов, что для монитора/подтверждений): если у шелла нет `HasActiveChildren` и статус не `None` → `Claude.Reset()`.
- Команды из `HotkeyMap`:
  - `SwitchProjectN` — если N ≤ Count.
  - `NewProject` — `Microsoft.Win32.OpenFolderDialog { InitialDirectory = settings.DefaultFolder }` → `AddOrFind` → если `Added` — создать вкладку, затем переключиться.
  - `CloseProject` — если у любой сессии `HasActiveChildren` — `MessageBox` «В проекте X запущены процессы. Закрыть?» (Да/Нет); `CloseAt`, `Dispose` сессий.
  - `ReopenProject` — `ReopenLast` → создать вкладку на индексе, переключиться.
  - `NewTerminal` — новая `TerminalSession` в папке текущего проекта, сделать активной.
  - `CloseTerminal` — если последний — как `CloseProject`; иначе подтверждение при `HasActiveChildren`, `Dispose`.
  - `Next/PrevTerminal` — циклически внутри проекта.
  - `Copy` — `Clipboard.SetText(Control.GetSelectedText())`. `hasSelection` для `HotkeyMap` = `!string.IsNullOrEmpty(GetSelectedText())`.
  - `Paste` — `Pty.Write(text)`; переводы строк нормализовать в `\r`; если в тексте есть перевод строки — обернуть в bracketed paste (`\e[200~ … \e[201~`), чтобы Claude Code не отправил сообщение на каждой строке.
  - `OpenSettings` — заглушка до Task 7.
- Выход шелла: в терминал вывести `"\r\n[процесс завершён — Enter для перезапуска]\r\n"` (через `TerminalOutput` соединения); следующий Enter → `Restart()`.
- Сохранение: на каждое `ProjectList.Changed`, смену активного проекта и при закрытии окна — `ProjectStore.Save` (положение окна — при закрытии).
- Закрытие окна: если хоть одна сессия `HasActiveChildren` — подтверждение со списком имён проектов; затем `Dispose` всех сессий.

- [ ] **Step 4: Ручная проверка** (`dotnet run --project src/VibeTerminal`)

1. Ctrl+N → выбрать `D:\cugop\pet-projects\tetris`, потом `твикс`, потом `web preview` → три вкладки с правильными именами, терминалы в своих папках (`pwd`).
2. Ctrl+1/2/3 переключают мгновенно; в фоновой вкладке запустить `1..300000 | % { $_ }`, переключаться во время вывода — UI не залипает. (Иконки статуса проверяются после подключения хуков в Task 7.)
3. Ctrl+Shift+N — второй терминал, появляется полоса терминалов; Ctrl+Tab переключает; Ctrl+W закрывает.
4. Ctrl+Shift+W закрыть проект, Ctrl+Shift+T вернуть — на том же месте.
5. В терминале `claude` → Ctrl+Shift+W → спрашивает подтверждение.
6. Многострочная вставка в поле Claude Code приходит одним сообщением.
7. `exit` → надпись, Enter → новый шелл.
8. Закрыть и открыть приложение → те же проекты в том же порядке, активный тот же, окно на месте.
9. Повторный запуск exe при открытом приложении → активируется первое окно.
10. Убить `VibeTerminal.exe` в Диспетчере задач при запущенном `ping -t 127.0.0.1` → `ping.exe` исчез.

- [ ] **Step 5: Commit** — `feat: project tabs, multiple terminals, hotkeys, persistence`

---

### Task 7: Меню вкладки, цвета, перетаскивание, отсутствующие папки, настройки

**Files:**
- Create: `src/VibeTerminal/Shell/TabColors.cs`, `src/VibeTerminal/SettingsWindow.xaml(.cs)`
- Modify: `src/VibeTerminal/MainWindow.xaml(.cs)`

**Interfaces:**
- Consumes: `ProjectList.SetColor/Rename/Move/AddOrFind/CloseAt`, `SettingsStore`, `AppSettings`.
- Produces: `static class TabColors { static IReadOnlyList<(string Name, string Hex)> Palette; }` — 10 цветов: Красный `#E06C75`, Оранжевый `#D19A66`, Жёлтый `#E5C07B`, Зелёный `#98C379`, Бирюзовый `#56B6C2`, Синий `#61AFEF`, Фиолетовый `#C678DD`, Розовый `#FF79C6`, Серый `#7F848E`, Белый `#ABB2BF`; плюс «Без цвета» (`null`).

- [ ] **Step 1: Контекстное меню вкладки проекта** — «Цвет ▸» (кружки палитры + «Без цвета»), «Переименовать…» (маленький диалог с TextBox, пустое = имя папки), «Открыть в проводнике» (`explorer.exe "<path>"`), «Новый терминал», «Закрыть проект». Все действия идут через `ProjectList` → автосохранение.
- [ ] **Step 2: Перетаскивание** — вкладки внутри полосы (`Move`); папка из проводника на полосу вкладок (`DataFormats.FileDrop`, берутся только каталоги) → как `NewProject` без диалога.
- [ ] **Step 3: Отсутствующая папка** — вкладка приглушена (opacity 0.5, имя зачёркнуто); вместо терминала панель: «Папка не найдена: <путь>» и кнопки «Указать заново…» (OpenFolderDialog → заменить `Path` и `Name` записи на месте, создать сессию) и «Убрать из списка».
- [ ] **Step 4: `SettingsWindow`** (`Ctrl+,` и шестерёнка) — поле «Папка для новых проектов» + «Обзор…», выбор шелла (ComboBox: Авто / PowerShell 7 / Windows PowerShell / Свой путь… с полем пути). «Сохранить» → `SettingsStore.Save`. Новый шелл применяется к новым терминалам. Блок «Claude Code»: статус (подключено / не подключено), кнопки «Подключить» (`ClaudeHooksInstaller.Install` с путём `VibeTerminal.Hook.exe` рядом с exe; показать путь резервной копии) и «Отключить». Если не подключено — при запуске тонкая полоса над вкладками «Подключить статусы Claude Code? [Подключить] [×]» (× прячет до следующего запуска). Ручная проверка: подключить, запустить `claude` в проекте A, дать задачу с субагентом, переключиться на B — на вкладке A ⟳ пока работает субагент, затем ◆; при запросе разрешения ◆, после ответа снова ⟳.
- [ ] **Step 5: Ручная проверка** — цвет вкладки сохраняется после перезапуска; переименование и сброс; перетаскивание меняет номер для Ctrl+N(цифра); перетащить папку из проводника; переименовать папку проекта на диске → после перезапуска вкладка приглушена, «Указать заново» работает; сменить папку по умолчанию → Ctrl+N открывает диалог там.
- [ ] **Step 6: Commit** — `feat: tab context menu, colors, drag-drop, missing folders, settings window`

---

### Task 8: Монитор ресурсов

**Files:**
- Create: `src/VibeTerminal/Monitor/ResourceMonitor.cs`
- Modify: `src/VibeTerminal/MainWindow.xaml(.cs)` (статус-бар)

**Interfaces:**
- Consumes: `SystemStats`, `ProcessSnapshot`, `ProcessTree.Descendants` (Task 5); `ProjectTab.Terminals[*].Pty.ProcessId` (Task 6).
- Produces: `sealed class ResourceMonitor : INotifyPropertyChanged` — `double CpuPercent`; `ObservableCollection<double> CpuHistory` (30 точек); `string MemoryText` (`"RAM 9.8 / 16.0 GB"`); `string ProjectText` (`"tetris: 420 MB · 3% CPU"`); `string SelfText` (`"VT: 64 MB"`); `void Start()`, `void Stop()`.

- [ ] **Step 1: Реализовать** — `DispatcherTimer` 2 с; сбор (`ProcessSnapshot.Take` + замеры) — в `Task.Run`, результат — в UI. Проект = объединение `Descendants` всех шеллов его терминалов (включая conhost/OpenConsole). `Self` = только `Environment.ProcessId`. `Stop()` при `WindowState.Minimized`, `Start()` при восстановлении.
- [ ] **Step 2: Статус-бар** — слева `CPU 12%` + мини-график (Polyline 60×14 px по `CpuHistory`), `RAM …`; по центру `ProjectText` активного проекта; справа `SelfText`. Шрифт 11 px, цвет `#9DA5B4`.
- [ ] **Step 3: Ручная проверка** — значения сходятся с Диспетчером задач (±10%); запуск `claude` в проекте поднимает его цифру; при свёрнутом окне CPU приложения ~0% (Диспетчер задач).
- [ ] **Step 4: Commit** — `feat: resource monitor status bar`

---

### Task 8b: Всплывающие уведомления о завершении работы ИИ в фоне

**Files:**
- Create: `src/VibeTerminal.Core/Claude/NotificationPolicy.cs`, `src/VibeTerminal/Shell/NotificationPopup.xaml(.cs)`, `src/VibeTerminal/Shell/NotificationManager.cs`
- Modify: `src/VibeTerminal/MainWindow.xaml.cs`, `src/VibeTerminal/SettingsWindow.xaml(.cs)` (галочка «Показывать уведомления»)
- Test: `tests/VibeTerminal.Core.Tests/NotificationPolicyTests.cs`

**Interfaces:**
- Consumes: `ClaudeStatusTracker.StatusChanged`/`WaitingForPermission` (Task 4), `AppSettings.Notifications` (Task 2), переключение проекта/терминала из Task 6.
- Produces: `enum NotifyKind { None, Finished, NeedsPermission }`; `static class NotificationPolicy { static NotifyKind Decide(ClaudeStatus previous, ClaudeStatus current, bool waitingForPermission, bool terminalVisible, bool enabled); }` — `None`, если `!enabled || terminalVisible`; `NeedsPermission`, если `current == Attention && waitingForPermission && previous != Attention`; `Finished`, если `previous == Working && current != Working && !waitingForPermission`; иначе `None`.
  - `sealed class NotificationManager` — `void Show(string title, string text, Action onClick)`; стопка до 4 окон в правом нижнем углу `SystemParameters.WorkArea`, отступ 12 px, каждое живёт 6 с.

- [ ] **Step 1: Падающие тесты** — `Finished_when_working_stops_in_background`, `Permission_request_in_background`, `No_notify_when_visible`, `No_notify_when_disabled`, `No_notify_when_attention_repeats`.
- [ ] **Step 2: FAIL.** - [ ] **Step 3: Реализовать `NotificationPolicy`.** - [ ] **Step 4: PASS.**
- [ ] **Step 5: UI** — `NotificationPopup`: `WindowStyle=None`, `ShowActivated=False`, `Topmost=True`, `ShowInTaskbar=False`, 320×72, фон `#2D2D2D`, цветная полоска цвета проекта слева, заголовок `"<проект>: готово"` (для терминала №2+ — `"<проект> · N: готово"`), подпись «Claude закончил работу» / «Claude ждёт разрешения» (для `NeedsPermission` заголовок `"<проект>: ждёт разрешения"`). Клик → `onClick` (окно `Activate()`, восстановить из свёрнутого, переключить на проект/терминал) и закрыть. В `MainWindow` на `StatusChanged` каждого трекера: `terminalVisible = (это активный терминал активного проекта) && WindowState != Minimized && IsActive`.
- [ ] **Step 6: Ручная проверка** — в проекте A запустить `claude`, дать задачу, переключиться на проект B → по окончании уведомление; повторить с открытым проектом A — уведомления нет; свернуть окно — уведомление есть; выключить в настройках — нет.
- [ ] **Step 7: Commit** — `feat: background completion notifications`

---

### Task 9: Сборка, замер памяти, README

**Files:**
- Create: `README.md`, `publish.ps1`

- [ ] **Step 1: `publish.ps1`** — `dotnet publish src/VibeTerminal -c Release -r win-x64 --self-contained false -p:PublishReadyToRun=true -o publish` (framework-dependent; ReadyToRun ускоряет старт). Убедиться, что в `publish` лежит `Microsoft.Terminal.Control.dll` (x64), `.pdb` движка не копируются (`<DebugType>none</DebugType>` в Release / исключить из публикации — они по 85 МБ).
- [ ] **Step 2: Замер** — запустить `publish\VibeTerminal.exe` с 5 проектами по одному терминалу, через 1 минуту простоя записать Working Set и Private Bytes `VibeTerminal.exe` и CPU в простое. Если > 100 МБ — записать цифру и главные статьи (например, сколько даёт каждый `TerminalControl`), но не оптимизировать без согласования (лимит мягкий).
- [ ] **Step 3: README** — что это, горячие клавиши (таблица из спеки), где хранятся данные, как собрать, результаты замера, примечание про пакет движка (версия, проверка подписи).
- [ ] **Step 4: `dotnet test` → все PASS; `publish.ps1` отрабатывает без ошибок.**
- [ ] **Step 5: Commit** — `chore: publish script, readme, memory measurement`
