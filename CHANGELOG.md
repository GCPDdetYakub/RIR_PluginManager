# Changelog / История версий

Groups of Revit versions / Группы версий Revit: **A** — 2021–2024 (.NET Framework 4.8), **B** — 2025.0–2025.4, 2026.0–2026.4 (.NET 8), **C** — 2025.5+, 2026.5+, 2027 (.NET 10).

## 1.22.0

### English

- **Packages: only the active version.** The version named in `<package>\manifest.txt` is shown, checked and disabled (in all its `net48` / `net7.0`… subfolders); other version folders are ignored and are not duplicates. Without a usable `manifest.txt`: the single version folder, or the newest one with a warning in the log. `manifest.txt` and `manifest.yml` are never renamed or changed.
- **User objects:** `.ghuser` in `Libraries` and extra folders are not user objects (Grasshopper does not load them) and are not touched. Objects are bound to a plugin manually (**Bind to plugin…** / **Unbind** in the card; stored for all Revit versions in `Addins\RIR_PluginManager\object-bindings.txt`, has priority), by the folder name (`UserObjects\X` ↔ `Libraries\X`) or by the Grasshopper tab (the `.ghuser` tab equals the component tab of exactly one plugin, read from its IL without running code). A plugin can have several object sub-rows (*Objects · Ladybug*, *Objects · Honeybee*), each with its own checkbox; profile keys do not change.
- **Names:** trailing *Components*, *Component*, *Grasshopper*, *GH* are not shown (*MeshEdit-Components* → *MeshEdit*); a `Libraries` row with more user objects than assemblies is named after its folder (*ladybug*), the assembly name is in the card, unless most of the objects are on the plugin's own tab and the assembly has the same name (*Ladybug*); a trailing version is not shown for packages either (*WiresRenderer 1.4.5* → *WiresRenderer*); the full name is in the card, search finds both.
- **Folders from the Grasshopper settings** (`Assemblies:Folders` in `grasshopper_kernel.xml`): source *Settings*, *check only*.
- **Grasshopper Profile** opens Grasshopper with one click when Rhino is not running: it starts Rhino and opens Grasshopper as soon as Rhino has loaded. If Rhino does not start loading within 60 s, a message is shown and logged. The same for the window buttons. The profile is applied once per session (repeated calls are silent); window actions are logged as *Window*.
- **Crash warning dialog:** buttons in one row; the text names the suspected plugin(s) and the crash date.
- **Check:** *installed once more* also by the `.gha` file name; in group A no *already loaded* warning for strong-named libraries.
- **Crash marker:** `loaded` only after 5 s without plugin loads and plugin errors; a suspect stays if its code threw errors in the session; assemblies loaded from memory are matched by assembly name.
- **IconFix counter:** the generated resource class is found by its structure (static `ResourceManager` field and property, BaseName from IL); log line *will not be restored once Harmony is removed*.
- **Window:** not-checked items show an empty ring with the tooltip *not checked*; the MARKS column is never narrower than the longest single mark; tooltips after 0.2 s; dialog buttons in one row with the main action on the right.
- **IronPython for Rhino 7** (Revit 2021–2024): `.ghpy` plugins get the IronPython libraries from `Rhino 7\Plug-ins\IronPython`; other add-ins (e.g. Dynamo) keep their own copies.
- **Plugin file names are restored earlier:** as soon as Grasshopper has loaded, without waiting for a return to the Revit window, and at the very start of Revit closing. Before, files could stay `.off` if Revit hung while closing.

### Русский

- **Пакеты: только активная версия.** Показывается, проверяется и отключается версия из `<пакет>\manifest.txt` (во всех её подпапках `net48` / `net7.0`…); другие папки версий не учитываются и не считаются дублями. Без подходящего `manifest.txt` — единственная папка версии или новейшая с предупреждением в логе. `manifest.txt` и `manifest.yml` никогда не переименовываются и не изменяются.
- **Пользовательские объекты:** `.ghuser` в `Libraries` и дополнительных папках не считаются объектами (Grasshopper их не грузит) и не трогаются. Объекты привязываются к плагину вручную (**«Привязать к плагину…» / «Отвязать»** в карточке; хранится для всех версий Revit в `Addins\RIR_PluginManager\object-bindings.txt`, важнее автоматики), по имени папки (`UserObjects\X` ↔ `Libraries\X`) или по вкладке Grasshopper (вкладка `.ghuser` совпала с вкладкой компонентов ровно одного плагина, читается из IL без выполнения кода). У плагина может быть несколько подстрок объектов («Объекты · Ladybug», «Объекты · Honeybee»), у каждой свой флажок; ключи профилей не меняются.
- **Названия:** служебные слова в конце («Components», «Component», «Grasshopper», «GH») не показываются («MeshEdit-Components» → «MeshEdit»); строка из `Libraries`, где объектов больше, чем сборок, называется по папке («ladybug»), имя сборки — в карточке, кроме случая, когда большинство объектов лежит на вкладке самого плагина и сборка называется так же («Ladybug»); у пакетов версия в конце тоже не показывается («WiresRenderer 1.4.5» → «WiresRenderer»); полное название — в карточке, поиск находит по обоим.
- **Папки из настроек Grasshopper** (`Assemblies:Folders` в `grasshopper_kernel.xml`): источник «Settings», «только проверка».
- **«Grasshopper Профиль»** открывает Grasshopper с одного нажатия и при незапущенном Rhino: запускает Rhino и открывает Grasshopper, как только Rhino загрузился. Если Rhino не начал загружаться за 60 с — сообщение на экране и строка в лог. Так же — кнопки окна. Профиль применяется один раз за сеанс (повторные вызовы — без записи в лог); действия окна пишутся в лог как «Окно».
- **Предупреждение «Revit уже падал»:** кнопки в одну строку; в тексте подозреваемый плагин (плагины) и дата падения.
- **Проверка:** «установлен ещё раз» — и по имени файла `.gha`; в группе A нет предупреждения «уже загружена» для библиотек со строгим именем.
- **Маркер падения:** отметка `loaded` — только после 5 с без загрузок и ошибок плагинов; подозрение остаётся, если код плагина в сеансе бросал ошибки; сборки, загруженные из памяти, сопоставляются по имени сборки.
- **Счётчик IconFix:** сгенерированный класс ресурсов находится по устройству (статические поле и свойство `ResourceManager`, BaseName из IL); строка лога «после удаления Harmony не восстановится».
- **Окно:** у непроверяемых пунктов — пустое кольцо и подсказка «не проверяется»; колонка ОТМЕТКИ не уже самой длинной одиночной отметки; подсказки через 0,2 с; кнопки диалогов в одну строку, главное действие справа.
- **IronPython для Rhino 7** (Revit 2021–2024): плагины `.ghpy` получают библиотеки IronPython из `Rhino 7\Plug-ins\IronPython`; у других надстроек (например, Dynamo) остаются свои копии.
- **Имена файлов плагинов возвращаются раньше:** сразу после загрузки Grasshopper, не дожидаясь возврата в окно Revit, и в самом начале закрытия Revit. Раньше файлы могли остаться `.off`, если Revit зависал при закрытии.

## 1.21.0

### English

- **New Plugin Manager window.** Header with the version line (`REVIT 2027.3|.NET 10 → RHINO 8.36|.NET 10`), the **RU | EN** switch and a close button; two screens — **Plugins** and **Settings**; status line at the bottom.
  - Plugins: enabled counter, **Check** button, profile block; sorting, filter *All / With notes / Disabled*, search; category checkboxes by check result; table with resizable columns (only the dragged separator moves: the column to its left and its right neighbour change, the others stay; widths are remembered); scroll strip with group marks; middle-button autoscroll; plugin card with notes, folder and files, resizable by its left edge.
  - Settings: 01 default profile, 02 newest shared libraries, 03 IconFix (groups B and C only); About: version, full paths to the data, profile and log folders, **Check for updates** (GitHub, on request only).
  - The window can be resized by any edge or corner; size and position are remembered.
  - Removed: the long explanation at the top, *All / None* buttons, *Restore all files*, *Same as Revit* language option.
- **User objects (`.ghuser`)** belong to their plugin: in the package folder for packages, in `UserObjects\<plugin folder>` for plugins in `Libraries`. The main checkbox turns assemblies and user objects on or off together; the *Assemblies* and *User objects* sub-rows are independent (all four combinations are allowed). Profiles get the `objects_off=` line (always present in new profiles); in old profiles objects follow the assemblies.
- **Default profile is always applied**: at every Rhino start, by the **Grasshopper Profile** button and selected when the window opens. The `autoapply` setting is removed. A profile applied from the window stays in effect until the end of the Revit session and does not change the default profile.
- **User objects without a plugin** (e.g. Ladybug Tools): every `UserObjects` subfolder without a matching `Libraries` folder is its own list item, named after the Grasshopper tab most of its `.ghuser` files use (read from the files, without Grasshopper); loose `.ghuser` files in the `UserObjects` root are grouped by tab.
- **Plugin names without the version**: the package name, the name the plugin reports to Grasshopper (`GH_AssemblyInfo`, read from metadata without running the plugin) or the assembly title; otherwise the folder name without a trailing version. The version is shown in the plugin card. Profile keys are unchanged.
- **Rhino version before Rhino starts**: RhinoCommon → `RhinoInside_CurrentKey` → Rhino.Inside default `RhinoKey` → installed Rhino suitable for the Revit runtime → `R7`/`R8`/`R9` folder. If it cannot be detected, the window says so and the profile is applied when Rhino starts.
- **Ribbon**: the button is renamed to **Grasshopper Profile**; new icons — a puzzle for Plugin Manager, a puzzle with an orange "play" for Grasshopper Profile. Rhino.Inside commands are found in the normal ribbon and in CompactTab mode; the found ID is written to the log. If the Rhino.Inside tab does not exist yet, the panel is created after Revit has loaded.
- **IconFix counter** (groups B and C): the log shows how many resources were restored through the standard resource class, WinForms forms and other paths.
- **Language**: at the first start it follows Revit, after that it is the user's choice.
- README: new window, `.ghuser`, diagnostics (hidden Rhino.Inside log). Fonts Inter and IBM Plex Mono (SIL OFL) are embedded.

### Русский

- **Новое окно Plugin Manager.** Шапка со строкой версий (`REVIT 2027.3|.NET 10 → RHINO 8.36|.NET 10`), переключателем **RU | EN** и кнопкой закрытия; два экрана — **Плагины** и **Настройки**; строка состояния внизу.
  - Плагины: счётчик включённых, кнопка **«Проверить»**, блок профиля; сортировка, фильтр «Все / С замечаниями / Отключённые», поиск; флажки категорий по результату проверки; таблица с изменяемой шириной колонок (двигается только перетаскиваемый разделитель: меняются колонка слева и соседняя справа, остальные стоят; ширины запоминаются); полоса прокрутки с метками групп; автопрокрутка средней кнопкой; карточка плагина с замечаниями, папкой и файлами, ширина меняется за левый край.
  - Настройки: 01 профиль по умолчанию, 02 новейшие общие библиотеки, 03 IconFix (только группы B и C); «О программе»: версия, полные пути к папкам данных, профилей и логов, **«Проверить обновления»** (GitHub, только по кнопке).
  - Окно тянется за любой край и угол; размер и положение запоминаются.
  - Убраны: длинное пояснение вверху, кнопки «Все / Ни одного», «Вернуть все файлы», вариант языка «Как в Revit».
- **Пользовательские объекты (`.ghuser`)** относятся к своему плагину: у пакетов — в папке пакета, у плагинов из `Libraries` — в `UserObjects\<папка плагина>`. Основной флажок включает и выключает сборки и объекты вместе; подстроки «Сборки» и «Пользовательские объекты» независимы (допустимы все четыре сочетания). В профилях появилась строка `objects_off=` (в новых профилях есть всегда); в старых профилях объекты следуют за сборками.
- **Профиль по умолчанию применяется всегда**: при любом запуске Rhino, кнопкой **«Grasshopper Профиль»** и выбран при открытии окна. Настройка `autoapply` убрана. Профиль, применённый в окне, действует до конца сеанса Revit и профиль по умолчанию не меняет.
- **Пользовательские объекты без плагина** (например, Ladybug Tools): каждая подпапка `UserObjects` без пары в `Libraries` — отдельный пункт списка с названием по вкладке Grasshopper, на которой лежит большинство её `.ghuser` (читается из самих файлов, без Grasshopper); `.ghuser` в корне `UserObjects` группируются по вкладке.
- **Названия плагинов без версии**: имя пакета, имя, которое плагин сообщает Grasshopper (`GH_AssemblyInfo`, читается из метаданных без запуска плагина), или название сборки; иначе имя папки без версии в конце. Версия показывается в карточке плагина. Ключи профилей не меняются.
- **Версия Rhino до его запуска**: RhinoCommon → `RhinoInside_CurrentKey` → `RhinoKey` Rhino.Inside → установленный Rhino, подходящий рантайму Revit → папка `R7`/`R8`/`R9`. Если определить не удалось, окно об этом пишет, а профиль применяется при запуске Rhino.
- **Лента**: кнопка переименована в **«Grasshopper Профиль»**; новые иконки — пазл у Plugin Manager, пазл с оранжевым «пуском» у «Grasshopper Профиль». Команды Rhino.Inside находятся и в обычной ленте, и в режиме CompactTab; найденный ID пишется в лог. Если вкладки Rhino.Inside ещё нет, панель создаётся после загрузки Revit.
- **Счётчик IconFix** (группы B и C): в логе видно, сколько ресурсов восстановлено через стандартный класс ресурсов, формы WinForms и прочими путями.
- **Язык**: при первом запуске — по языку Revit, дальше — выбор пользователя.
- README: новое окно, `.ghuser`, диагностика (скрытый лог Rhino.Inside). Встроены шрифты Inter и IBM Plex Mono (SIL OFL).

## 1.20.0

- English interface; the language follows Revit by default and can be switched in the window. / Английский интерфейс; по умолчанию язык как у Revit, переключается в окне.

## 1.19.0

- Crash marker: after a crash while Grasshopper was loading or opening, the next Revit start names the suspected plugin and offers to disable it; the plugin is marked in the window. / Маркер падения: после падения при загрузке или открытии Grasshopper следующий запуск Revit называет подозреваемый плагин и предлагает его отключить; плагин помечается в окне.

## 1.18.0

- One shared list of disabled files for all Revit versions (`disabled-plugins.txt`) with the owning process; two Revit sessions no longer undo each other's changes. / Один общий список отключённых файлов для всех версий Revit (`disabled-plugins.txt`) с процессом-владельцем; два открытых Revit больше не сбивают отключения друг друга.

## 1.17.1

- `restore.ps1`: errors are caught, files that could not be restored stay in the list, exit codes. Scripts check whether Revit is running; `install.ps1` stops instead of silently building for .NET 10. / `restore.ps1`: ошибки перехватываются, невосстановленные файлы остаются в списке, коды выхода. Скрипты проверяют, запущен ли Revit; `install.ps1` останавливается вместо молчаливой сборки под .NET 10.

Earlier versions: see [Releases](../../releases). / Более ранние версии: см. [Releases](../../releases).
