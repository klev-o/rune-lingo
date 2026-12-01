# Проверка перед публичной публикацией

Проверено 1 декабря 2026 года для аддона 0.8.3 и Companion 0.13.1. Установленный клиент WoW Forever 1.60.1, сборка 71139. Проверки Windows и автоматические проверки описаны отдельно от результатов в живой игре в [статусе проекта](STATUS.md).

## Правила Blizzard

Lua-файлы читаемы, аддон и перевод бесплатны, в игровом интерфейсе отсутствуют реклама и сбор пожертвований. Это соответствует указанным требованиям к бесплатности, видимости исходников и рекламе. Blizzard также оставляет за собой право оценивать влияние аддонов на игру и отключать их. [WoW UI Add-On Development Policy](https://eu.forums.blizzard.com/en/wow/t/wow-user-interface-add-on-development-policy/1642/1)

Код ограничивает Pixel Relay выбранными каналами обычного чата. При защите игровых данных или блокировке чата аддон пропускает значения и при блокировке сбрасывает очередь. Companion читает видимые пиксели в активном окне и выводит перевод в отдельном окне Windows. Доступа к памяти игры, перехвата сетевого трафика, инъекции ввода и отправки сообщений от лица игрока в этом пути нет. [Описание Pixel Relay](PIXEL_RELAY.md)

EULA Blizzard содержит ограничения на неразрешённые сторонние программы и считывание данных игры. Официального разъяснения, которое прямо разрешает именно связку Pixel Relay и отдельного Windows-окна в WoW Forever, при проверке не найдено. Рекомендуется до публичной публикации уточнить применимость правил через контакт из политики аддонов `WoWUI@blizzard.com`. [Blizzard EULA, раздел 1.C](https://www.blizzard.com/en-us/legal/08b946df-660a-40e4-a072-1fbde65173b1/blizzard-end-user-license-agreement)

### Черновик письма Blizzard

> Hello, I’m preparing RuneLingo, a free, source-available chat translation tool for World of Warcraft: Forever. Its Lua add-on receives ordinary chat from channels the player enables and skips protected or censored chat. When chat is restricted, the add-on stops transmitting and clears its queue. While WoW is foregrounded, a separate local Windows app reads a small visible color strip drawn by the add-on. The app translates chat using a model on the player's PC and draws an independent Windows overlay. Replies are manually copied and sent by the player. The tool does not read game memory or network traffic, inject input, or access protected game data. Does the use of this visible signal and external display for ordinary chat comply with the UI Add-On Development Policy and the EULA for World of Warcraft: Forever?

## Лицензии и состав файлов

- Код RuneLingo выпускается по MIT. Скриншоты и элементы интерфейса WoW сохраняют права Blizzard. Для аватара CurseForge используется собственная руна RuneLingo. [Лицензия MIT](../LICENSE)
- Windows-установщик включает лицензии и уведомления .NET из восстановленных пакетов, а также условия Microsoft .NET Library. Мастер показывает условия перед установкой. Переносимый ZIP использует отдельно установленный Windows Desktop Runtime. [Уведомления о сторонних компонентах](../THIRD_PARTY_NOTICES.md) · [Лицензирование сборок .NET](https://github.com/dotnet/runtime/blob/main/docs/project/licensing-assets.md)
- Ollama и веса моделей загружаются отдельно. У TranslateGemma действуют условия Gemma. В файле уведомлений перечислены условия моделей из каталога. [Лицензия Ollama](https://github.com/ollama/ollama/blob/main/LICENSE) · [Gemma Terms](https://gemma.ai/resources/terms/)
- Тестовый установщик не имеет подписи издателя. Контрольные суммы сопровождают файлы, но не заменяют подпись. [Инструкция выпуска](RELEASE.md)
