# Strafe Analyzer Local • CS:S x64

[Download the latest release](https://github.com/chigusberger/strafe-analyzer-local/releases/latest) · [English setup guide](docs/START-EN.txt)

Open **Insert → Appearance** to change the scale and opacity of Graph, Sync, Route, Stats and the live settings menu. Changes are saved per panel.

Рабочая ветка develop. Прототип для тренировок на собственном Windows-сервере на том же ПК. Сначала прочитайте [инструкцию запуска](docs/START-RU.txt) и [матрицу функций и ограничений](docs/features.md). Для проверки вне игры можно сразу открыть локальный повтор shavit v12 или .sal. Статус готовности в игре появляется только после приёма новых команд игрока.

[Исходный проект Daniel Currey](https://github.com/spicy/strafe-analyzer), MIT. Старые strafe analyzer.sln и каталог C++ сохранены для сопоставления с оригиналом. Они не входят в новую сборку. В этой версии нет внедрения DLL, клиентских хуков, загрузчика сетевых компонентов или удалённой авторизации. Не подключайтесь к защищённым сессиям.

## Устройство

Launcher автоматически находит srcds.exe (x86) и srcds_win64.exe (x64) с плагином версии 1.1 на этом ПК. Выбирайте разрядность выделенного сервера по совместимости плагинов. Клиент CS:S, Launcher и ядро анализа остаются x64. Для обоих серверов используется один формат телеметрии. Адрес появляется до входа в игру. Кнопка «Копировать» помещает в буфер команду connect с найденным IPv4 и портом. При нескольких серверах папка выбирает конкретный экземпляр. Если уже установлен strafe_local.smx 1.1, достаточно обновить приложение.

Файл strafe_local.endpoint содержит три 32-битных слова little-endian (SAL2, hostip, hostport). Launcher проверяет время запуска процесса, локальную принадлежность адреса и диапазон порта. Пара адреса и порта повторяется в запросе после идентификатора, времени и SAL2. Плагин отклоняет несовпадающий запрос. При смене процесса или адреса начинается новая сессия. Программа не сканирует сеть и не подключает игрока автоматически.

- Server/strafe_local.sp — адаптер [SourceMod SDK Tools](https://sm.alliedmods.net/new-api/sdktools_hooks/OnPlayerRunCmdPre). Только локальный человек, CS:S, sv_lan 1, -insecure и свежий запрос от приложения. Пишет поля команды и состояния до симуляции в кольцевой файл. Не отправляет команд игроку.
- Core/Movement.cs — нормализованный тик, анализ, история и оценки без зависимостей от процесса игры и UI.
- Core/Storage.cs — чтение пакетов, локальная запись и импорт повторов. Заголовок SAL1, идентификатор запроса, поколение потока, счётчик, 64 байта под имя карты. Далее 2048 слотов по 96 байт. Значения int32/float32 little-endian. Номер слота дублируется в конце. Последовательность публикуется после записи слота.
- Launcher/Integration.cs — проверка запуска через локальный WMI, версии client.dll, активности окна и срока запроса. Запрос обновляется примерно раз в секунду и истекает через 3–4 секунды без приложения.
- Launcher/MainForm.cs, Hud.cs и Settings.cs — WinForms, внешний HUD, повтор, настройки и журнал. Требуется оконный или безрамочный режим.

## Сборка

Windows x64, PowerShell 7, .NET SDK 9, установленный .NET Framework 4.7.2 targeting pack, [SourceMod 1.12.0.7265 Windows](https://sm.alliedmods.net/smdrop/1.12/sourcemod-1.12.0-git7265-windows.zip). Сборка локально работает без загрузки пакетов при наличии этих инструментов. В CI архив компилятора проверяется по SHA-256. На ПК для запуска приложения достаточно .NET Framework 4.7.2 или новее. Для живой телеметрии нужен совместимый сервер с Metamod:Source и SourceMod той же разрядности, что и сервер.

```powershell
./build.ps1 -Scripting 'C:\CSS_BHOP\cstrike\addons\sourcemod\scripting'
```

Скрипт собирает Release, запускает тесты, компилирует плагин, проверяет PE32+ AMD64 и SMX и создаёт artifacts/StrafeAnalyzerLocal-Windows-x64.zip. В GitHub Actions скачайте артефакт нужного запуска ветки develop. Если GitHub добавил внешнюю упаковку, распакуйте также внутренний ZIP.

## Дополнительные проверки

```powershell
./tools/Audit.ps1 -Research C:\StrafeAnalyzerResearch
./build.ps1 -ExtraInputs @('C:\path\to\Counter-Strike Source','C:\path\to\run.replay')
```

Допустимы путь к установленной игре для проверки отпечатка, локальные файлы shavit v12 и test_frames.bin из изолированной проверки. Для этой проверки на отдельной копии выделенного сервера с SourceMod скомпилируйте Tests/fixture.sp тем же spcomp64 с путём include, поместите только на тестовый сервер и запустите его с -saltest -insecure -ip 127.0.0.1 +sv_lan 1 +map de_dust2. Файл появится в cstrike/addons/sourcemod/data. Тест использует тот же сериализатор с двумя синтетическими снимками, не требует игрока и не входит в пакет. Сборка и тесты не подтверждают работу внутри клиента.
