# Исследование совместимости WoW Forever

## Целевой клиент

Локальная установка Battle.net имеет продукт `wowf`, версию `1.60.1.71139` и папку `_forever_`. Сборка аддона использует `Interface: 16001` на основании замеров авторов Forever Addon Kit и манифеста Blizzard из ветки Forever. Старт аддона на этом клиенте нужно подтвердить в игре.

- [Анонс WoW Forever от Blizzard](https://worldofwarcraft.blizzard.com/en-us/news/24315821)
- [Манифест игрового чата](https://github.com/Gethe/wow-ui-source/blob/forever/Interface/AddOns/Blizzard_ChatFrameBase/Blizzard_ChatFrameBase.toc)
- [Замеры автора Forever Addon Kit](https://github.com/Thunderz96/forever-addon-kit)

## Источники сообщений и вывод

| Сценарий | Подтверждённая основа и следующий тест |
| --- | --- |
| Lua-события | Ветка клиента содержит реализацию чат-фреймов и описание проверки `issecretvalue`. Аддон слушает события `/s`, группы и гильдии и пропускает текст и автора, если доступ нельзя подтвердить. Нужны замеры событий вне и внутри экземпляра, в бою и после боя. |
| Журнал чата | Исходные образцы журналов показывают префикс времени, тег `\|Hchannel:` и простой формат `Имя says: текст`. Парсер `/s` проверен на синтетических репликах в английском и русском форматах. Для Forever остаются открытыми фактические форматы, покрытие каналов, кодировка и буферизация. |
| Pixel Relay | В RuneLingo реализована передача через цветовую полосу и проверена совместимость Lua и C# на синтетических кадрах. Следующий тест — собственное `/s` в живой игре с изменением DPI, разрешения и масштаба интерфейса. [Протокол](PIXEL_RELAY.md) |
| OCR | Кандидаты для сравнения — Windows OCR, Tesseract и PaddleOCR. Нужны скриншоты тестового окна и замеры игрового шрифта, переносов и точности для кириллицы и CJK. |
| Показ AI-перевода | Текущий прототип использует отдельное окно Windows поверх приложений. Позиционирование относительно чата, видимость при переключении окон и поведение на нескольких мониторах требуют проверки. |

- [Исходники чат-фрейма Forever](https://github.com/Gethe/wow-ui-source/tree/forever/Interface/AddOns/Blizzard_ChatFrameBase)
- [Описание Secret Values от Blizzard](https://worldofwarcraft.blizzard.com/en-us/news/24246290)
- [Описание `issecretvalue` в документации клиента Forever](https://github.com/Gethe/wow-ui-source/blob/forever/Interface/AddOns/Blizzard_APIDocumentationGenerated/FrameScriptDocumentation.lua)
- [Опубликованный исходный образец старого журнала WoW](https://dspace.library.uvic.ca/server/api/core/bitstreams/290ca9a7-26ae-4244-a85c-1645ff67f45a/content)
- [Описание Pixel Relay автором Forever Translate](https://www.curseforge.com/wow/addons/forever-translate)

## Практика существующих продуктов

- WOWGLING описывает повторное использование установленной Ollama и модели, а также отдельный экран перевода. [Сайт WOWGLING](https://wowgling.com/)
- TranslateProbe описывает внешний интерфейс для переводов. Подход взят за ориентир для отдельного окна Companion. [Репозиторий TranslateProbe](https://github.com/Mouchoir/WoW-Chat-Translator)
- Для UX оригинала и исходящего сообщения зафиксированы страницы авторов Chat Live Translator, ChatBridge Translator и Chat-Translator. Ручной сценарий RuneLingo показывает оригинал рядом с переводом и отдаёт исходящий текст через явное копирование. [Chat Live Translator](https://www.curseforge.com/wow/addons/chat-live-translator) · [ChatBridge Translator](https://www.curseforge.com/wow/addons/chatbridge-translator) · [Chat-Translator](https://www.curseforge.com/wow/addons/chat-translator)

## Решение для прототипа

Вариант на .NET 10 и WinForms выбран для первой сборки. SDK, desktop runtime и комплект целевых библиотек уже установлены. Нативные контролы дают системный трей, масштабирование Windows и локальный запуск без WebView. Выбор стека для итоговой сборки зависит от замеров памяти, времени запуска, размера дистрибутива и возможностей захвата экрана. Ядро вынесено в отдельный проект, границы между источником, сообщением и переводчиком выражены интерфейсами. [Исходники WinForms](https://github.com/dotnet/winforms)

Ollama используется по адресу `127.0.0.1:11434`. Рекомендован `qwen3:4b-instruct` размером около 2,5 ГБ. Для проверки связи подходит уже установленная `qwen3:0.6b`. Сравнение качества, потребления ресурсов и лицензирование дистрибутива остаются отдельными задачами. [API Ollama](https://docs.ollama.com/api/chat) · [Qwen3 4B Instruct](https://ollama.com/library/qwen3:4b-instruct)
