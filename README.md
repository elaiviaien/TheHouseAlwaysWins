# The House Always Wins

Нуарна гра про круп'є в казино на **Godot 4.7.2 (.NET / C#)**.

## Можливості версії
- **Три столи з випадковою ротацією:** Блекджек (підглядання, перекладання, підміна карти), Європейська рулетка (імпульс, заряд і нагрів магніту), Кості (підготовка відскоку від бортика).
- **Три зміни зі зростанням складності:** план прибутку, окремий гаманець круп'є (зарплата, бонус, чайові, журнал грошей), збереження та «Продовжити».
- **Удача й ризик:** удача круп'є та кожного гостя (`X/100`), казино-автомат і підкидання монетки, шкали гніву боса й підозри залу з текстовими причинами.
- **Меню, навчання, ілюстрований гайд та каталог мініігор:** «Фішки на сукні», «Перевірка колоди», «Ритм руху», «Пам'ять карт», «Стеження за картою», «Змінена ставка», «Точний слід».
- **Налаштування й звук:** окрема гучність музики та ефектів, вимкнення звуку, повний екран, розширені таймінги (допомога з точними діями), пауза (`Esc`).

## Запуск і збірка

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
godot --path .
```

### Автоматизована smoke-перевірка у Godot
```bash
godot --headless --path . -- --smoke-test
```

### Експорт Windows-збірки
```bash
godot --headless --path . --export-release "Windows Desktop" build/windows/TheHouseAlwaysWins.exe
```

Звіт перевірки релізу: [docs/testing/reports/2026-11-26-release-verification.md](docs/testing/reports/2026-11-26-release-verification.md).
