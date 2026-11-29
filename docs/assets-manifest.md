# Звідки графіка й звук

Короткі титри є в [CREDITS.md](../CREDITS.md).

## Ілюстрації столу

Тло, руки круп'є, портрети гостей і графіка «Фішок на сукні» прийшли з навчального прототипу. У його реєстрі для цих восьми зображень вказано ImageGen.

- Тло й руки лежать у `assets/art/reference/` (`table-noir-v1.png`, `hands-noir-v1.png`).
- `clients-noir-v1.png`, `clients-watching-v1.png` і `clients-alarmed-v1.png` у тій самій папці містять портрети для спокою, уваги й тривоги.
- Поле, склянку та фішку шукай у `assets/art/minigames/` (`coin-flick-board-v1.png`, `coin-flick-cup-v1.png`, `coin-flick-token-v1.png`).

У `clients-noir-v1.png` прибрали зелену облямівку з напівпрозорих країв за допомогою ImageGen. Розмір 2172 × 724, прозорість і розташування портретів зберегли. Точні параметри генерації та ретуші в реєстрі відсутні. [Умови OpenAI](https://openai.com/policies/row-terms-of-use/).

## Знімки для посібника

Знімки в `assets/art/guide/` зроблені в Godot командою `--capture-screens` у вікнах 1280 × 800 і 960 × 600. Готові ілюстрації зменшені до 896 × 560. Для повторного знімання команди є в [README](../README.md#перевірка).

- Сід 19 дає стіл після роздачі (`cards.png`), рулетку під час імпульсу (`wheel-pulse.png`), кості біля мітки сили (`dice.png`) і підсумок першої зміни (`shift-summary.png`).
- Для «Фішок на сукні» використано сід 41 (`coins.png`), для відкритої колоди сід 31 (`deck.png`).
- Вправи `micro-Hold.png`, `micro-Memory.png`, `micro-Track.png`, `micro-Search.png` і `micro-Trace.png` знято із сідом 53. Для екрана налаштувань (`table-help.png`) сід не потрібен.

## Іконки

У [table-icons.svg](../assets/art/reference/table-icons.svg) іконки стоять по 32 пікселі в порядку переліку [TableIcon](../src/table/TableIcons.cs). Якщо міняєш малюнок, збережи місце іконки. У [luck-games.svg](../assets/art/reference/luck-games.svg) автомат і дві сторони монетки можна редагувати окремо в групах `SlotMachine`, `Heads` і `Tails`.

## Музика й ефекти

Музику взяли з навчального прототипу. Його скрипт `generate_cinematic_audio.py` зробив дві 48-секундні петлі. У грі звучить `noir-score.wav`, а `noir-tension.wav` лишається в ресурсах.

Із прототипу також прийшли `card.wav`, `chips.wav`, `loss.wav`, `page.wav`, `payout.wav`, `success.wav`, `warning.wav` і `whoosh.wav`. Окремої ліцензії для цих доріжок і ефектів у реєстрі немає.

`deck.wav` можна відтворити командою `python tools/audio/deck.py`. Скрипт накладає короткі звуки паперу і щоразу записує той самий WAV. Для цього ефекту окремої ліцензії також не встановлено.

## Відео

[Доповнення до презентації](technical-demo.mp4) змонтовано з кадрів Godot, знімків гри та уривків коду блекджеку, ризику й столу. Тривалість 72 секунди, звуку немає.
