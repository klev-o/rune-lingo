# Первая публикация RuneLingo на CurseForge

| Поле | Значение |
| --- | --- |
| Game / Class | World of Warcraft / Addons |
| Name | RuneLingo |
| Project ID | 1844432 |
| Summary | Free local chat translation for World of Warcraft: Forever (requires RuneLingo Companion for Windows). |
| Category | Chat & Communication |
| License | MIT License |
| Source | https://github.com/klev-o/rune-lingo |
| Issues | https://github.com/klev-o/rune-lingo/issues |
| Description | [Английское описание с русской версией ниже](DESCRIPTION.md) |
| Logo | [runelingo-avatar.png](media/runelingo-avatar.png), 400 × 400 px |

## Что сделать в кабинете

1. Войти в [CurseForge Authors](https://authors.curseforge.com/#/projects/create/choose-game), нажать **Create Project**, выбрать **World of Warcraft** и заполнить поля из таблицы.
2. Указать исходники в поле **Source** и описать обязательный Windows Companion в тексте проекта. Уточнить допустимый способ указать инструкции для отдельного приложения, если это потребуется при модерации. Не добавлять прямых ссылок на загрузку файлов в описание. [Инструкция CurseForge](https://support.curseforge.com/support/solutions/articles/9000197241-creating-and-submitting-a-project) · [Правила модерации](https://support.curseforge.com/support/solutions/articles/9000197279-moderation-policies)
3. В **Images** добавить скриншоты из списка ниже. В качестве первого кадра взять окно входящего перевода в игре, когда будет сделан чистый снимок. Пока можно поставить настройки каналов.
4. В **Files → Upload File** выбрать `RuneLingo-addon-0.8.3.zip`. Указать совместимость **Forever / 1.60.1**. Выбрать **Beta** для первого тестирования или **Release** после проверки игры и решения о публичном запуске. Вставить [текст изменений](CHANGELOG.md). Если доступен ручной выпуск, оставить файл на ручном выпуске до завершения проверок.
5. Отправить проект на проверку и дождаться ответа. После одобрения и решения о выпуске опубликовать файл. Затем проверить чистую установку из CurseForge App в клиент Forever и обновление с предыдущего файла.

В CurseForge передаётся только архив аддона. Windows-установщик, переносимый Companion и контрольные суммы размещаются в GitHub Releases.

## Галерея

| Файл | Заголовок в CurseForge |
| --- | --- |
| [02-addon-channel-settings.png](media/02-addon-channel-settings.png) | Choose which chat channels to translate |
| [01-addon-menu.png](media/01-addon-menu.png) | RuneLingo menu in World of Warcraft: Forever |
| [03-companion-model-catalog.png](media/03-companion-model-catalog.png) | Choose a local model for your PC |
| [04-companion-glossary.png](media/04-companion-glossary.png) | Customize translation for WoW slang |

Два кадра Companion сняты до появления вкладки Settings. Для главного кадра галереи снять актуальное окно перевода в WoW. Можно написать самому через `/s`, например `Are you ready to enter the dungeon?`, и показать оригинал с переводом. Перед снимком скрыть имена и данные чата других игроков, включая имена на фоне. Следующим кадром показать свой черновик и результат его перевода.

## Уточнение для модерации CurseForge

> RuneLingo is a free World of Warcraft: Forever add-on. The add-on ZIP contains Lua source and its MIT license. Translation requires a separate Windows Companion and a local Ollama model. The add-on sends ordinary selected chat to Companion via an on-screen pixel strip. Is it appropriate to link the public source repository in the Source field and keep the Companion installation instructions in its README?

## Последующие выпуски

Для автоматической отправки ZIP настроить переменные и секрет в GitHub по [инструкции выпуска](../RELEASE.md). В `docs/curseforge/CHANGELOG.md` описать изменения, увеличить версию в `RuneLingo.toc` и отправить изменения в `main`. После сборки GitHub отправит ZIP на модерацию. CurseForge опубликует файл после одобрения.
