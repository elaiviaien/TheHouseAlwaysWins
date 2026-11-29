# The House Always Wins

Ти круп'є в підпільному казино. За три зміни треба виконати план прибутку. Можна чесно вести блекджек, рулетку й кості, а можна підглянути карту, втрутитися магнітом або підготувати відскок. Якщо гості помітять трюк, зросте підозра.

Першого разу зручніше почати з «Навчання». Якщо хочеш одразу спробувати конкретний стіл чи вправу, відкрий «Мініігри». Там же є посібник і докладні правила. Кампанія зберігається між раундами. Повернутися до гри можна через «Продовжити зміну».

Докладніше про правила й цілі є в [GDD](GDD.md).

## Запуск і збірка

Потрібні Godot 4.7.2 .NET і .NET SDK із підтримкою .NET 8. Відкрий `project.godot` у редакторі й натисни F5. З термінала в корені репозиторію можна запустити так.

```bash
dotnet build House.Game.csproj
godot --headless --path . --import
godot --path .
```

Для експорту встанови шаблони Godot і створи папку `build/windows`. Потім запусти команду з кореня репозиторію.

```bash
godot --headless --path . --export-release "Windows Desktop" build/windows/TheHouseAlwaysWins.exe
```

## Де шукати сцени

- [FirstTable.tscn](src/table/FirstTable.tscn) містить розкладку столу, місця гостей і показники.
- [MainMenuScreen.tscn](src/screens/MainMenuScreen.tscn), [SettingsScreen.tscn](src/screens/SettingsScreen.tscn) і [MinigameCatalogScreen.tscn](src/screens/MinigameCatalogScreen.tscn) містять основні екрани меню. Список вправ завантажується з [minigames.json](src/screens/config/minigames.json).
- [MicroChallengeOverlay.tscn](src/table/MicroChallengeOverlay.tscn) задає спільну панель для шести вправ. Конкретна вправа додає на неї свої елементи під час гри.

Є коротке [відео з редактора](docs/technical-demo.mp4) на 1 хв 12 с. У ньому видно стіл, карту дилера, шкали ризику й паузу.

## Перевірка

Щоб перевірити правила й підрахунки, вистачить .NET SDK.

```bash
dotnet test House.Game.sln
```

Якщо встановлено Python 3, одна команда запустить тести xUnit, збере гру та перевірить її в Godot. Якщо `godot` немає в PATH, підстав шлях до виконуваного файла.

```bash
python tests/run.py --godot godot
```

Після звичайної збірки перевірку Godot можна запустити окремо через `godot --headless --path . -- --smoke-test`. Щоб зібрати гру без цих команд, додай `-p:IncludeGameChecks=false` до `dotnet build`. Релізний експорт їх пропускає.

Для оновлення ілюстрацій посібника є `godot --path . --resolution 960x600 -- --capture-screens`. Якщо перевіряєш Windows-збірку руками, почни з [короткого списку](docs/testing/manual-scenarios.md).
