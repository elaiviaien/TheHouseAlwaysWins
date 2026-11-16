# The House Always Wins

Нуарна гра про круп'є в казино на **Godot 4.7.2 (.NET / C#)**.

[Технічне доповнення до презентації](docs/technical-demo.mp4) (1 хв 12 с). У відео показано стіл у редакторі Godot, приховану карту дилера, обробку ризику й виправлення паузи.

## Можливості версії
- **Три столи з випадковою ротацією:** Блекджек (підглядання, перекладання, підміна карти), Європейська рулетка (імпульс, заряд і нагрів магніту), Кості (підготовка відскоку від бортика).
- **Три зміни зі зростанням складності:** план прибутку, окремий гаманець круп'є (зарплата, бонус, чайові, журнал грошей), збереження та «Продовжити».
- **Удача й ризик:** удача круп'є та кожного гостя (`X/100`), казино-автомат і підкидання монетки, шкали гніву боса й підозри залу з текстовими причинами.
- **Меню, навчання, ілюстрований гайд та каталог мініігор:** «Фішки на сукні», «Перевірка колоди», «Ритм руху», «Пам'ять карт», «Стеження за картою», «Змінена ставка», «Точний слід» та «Імпульс магніту».
- **Налаштування й звук:** окрема гучність музики та ефектів, вимкнення звуку, повний екран, розширені таймінги (допомога з точними діями), пауза (`Esc`).

## Запуск і збірка

Для запуску всіх перевірок однією командою потрібні Python 3, .NET SDK та Godot .NET. Виконайте `python tests/run.py --godot godot`. Замість другого `godot` можна вказати шлях до виконуваного файлу рушія. Скрипт завершується на першій помилці. Без параметра `--godot` запускаються чотири консольні проєкти.

### Автотести (без Godot)
```bash
dotnet run --project tests/core/House.Core.Checks.csproj
dotnet run --project tests/clients/House.Clients.Checks.csproj
dotnet run --project tests/risk/House.Risk.Checks.csproj
dotnet run --project tests/table/House.Table.Checks.csproj
```

### Збірка й запуск у Godot 4.7.2 .NET
```bash
dotnet build House.Game.csproj
godot --headless --path . --import
godot --path .
```

Посібник відкривається з каталогу «Мініігри». Кнопка «Докладні правила» в посібнику відкриває правила трьох столів.

### Сцени в редакторі

Відкрийте `project.godot` у Godot .NET. У [FirstTable.tscn](src/table/FirstTable.tscn) можна редагувати розкладку столу та HUD, у [MainMenuScreen.tscn](src/screens/MainMenuScreen.tscn) - навігацію меню, у [MicroChallengeOverlay.tscn](src/table/MicroChallengeOverlay.tscn) - спільну панель шести вправ. Під час гри скрипти заповнюють ці вузли даними раунду й додають потрібні для конкретної вправи елементи.

У [SettingsScreen.tscn](src/screens/SettingsScreen.tscn) можна змінити підписи, розміри й крок повзунків. У [MinigameCatalogScreen.tscn](src/screens/MinigameCatalogScreen.tscn) розміщено пошук, панель фільтрів і список. Вміст списку береться з [minigames.json](src/screens/config/minigames.json).

### Автоматизована перевірка у Godot
```bash
godot --headless --path . -- --smoke-test
```

[Перевірки інтерфейсу](tests/screens/godot/) запускаються в Godot і використовують тимчасові файли збережень та налаштувань. Щоб зібрати гру без цих перевірок, виконайте `dotnet build House.Game.csproj -p:IncludeGameChecks=false`. Для відновлення команд перевірки повторіть звичайну збірку. Для перевірки вигляду в реальному вікні можна окремо запустити `godot --path . --resolution 960x600 -- --capture-screens`.

### Експорт Windows-збірки
```bash
godot --headless --path . --export-release "Windows Desktop" build/windows/TheHouseAlwaysWins.exe
```

Для [ручної перевірки](docs/testing/manual-scenarios.md) розпакуйте збірку й запустіть `TheHouseAlwaysWins.exe`. Перевіряйте пошкоджені збереження та відмову запису в окремому тестовому профілі.
