# SberDisk Client

Клиент для шаринг-ссылок SberDisk:

- **SberDisk Drive** — Windows-приложение с треем и дисками (WinFsp)
- **sberdisk** — CLI (`ls` / `get` / `put`)

Стек: **C# / .NET 11**.

## Требования

- [.NET 11 SDK](https://dotnet.microsoft.com/download/dotnet/11.0) (для сборки)
- [WinFsp **2.2+**](https://winfsp.dev/) (для букв дисков; ставится/обновляется инсталлятором; нужен тот же major.minor, что у `winfsp.net`)

## Сборка

```powershell
cd E:\work\sberdisk-client
dotnet build SberDisk.sln -c Release
```

## Тесты

```powershell
dotnet test SberDisk.sln -c Release
```

Артефакты:

```text
SberDisk.App\bin\Release\net11.0-windows\SberDisk.Drive.exe
SberDisk.Cli\bin\Release\net11.0-windows\sberdisk.exe
```

## SberDisk Drive (GUI)

### Запуск

```powershell
.\SberDisk.App\bin\Release\net11.0-windows\SberDisk.Drive.exe
```

### Возможности

- Автозапуск при входе пользователя (чекбокс в настройках)
- Значок в трее:
  - **белый** — все подключения OK
  - **красный** — ошибка хотя бы у одного / нет подключений / нет WinFsp
- Клик по значку → окно настроек
- Список подключений: буква диска, ссылка, пароль (`********`)
- Добавить / Изменить / Удалить
- При OK в форме проверяется API; `ViewDownload` → диск только для чтения
- Пароли в Windows Credential Manager
- Конфиг: `%AppData%\SberDisk\connections.json`

### Установка

```powershell
# собрать Release, затем:
powershell -ExecutionPolicy Bypass -File .\installer\install.ps1 -EnableAutostart
```

Либо скомпилировать Inno Setup скрипт [`installer/SberDiskDrive.iss`](installer/SberDiskDrive.iss) (после `dotnet build -c Release`).

Подробности архитектуры: [`docs/ARCHITECTURE.md`](docs/ARCHITECTURE.md).

## CLI

```powershell
.\SberDisk.Cli\bin\Release\net11.0-windows\sberdisk.exe --help
```

### Команды

```powershell
sberdisk meta <share-url-or-token> [--password PWD]
sberdisk ls   <share-url-or-token> [--password PWD] [--path /] [--json]
sberdisk get  <share-url-or-token> <remote-name-or-id> [local-path] [--password PWD]
sberdisk put  <share-url-or-token> <local-file> [--password PWD] [--path /]
sberdisk rm   <share-url-or-token> <remote-name-or-id> [--password PWD] [--path /]
```

Пароль: `--password` / `-p`, либо `SBERDISK_PASSWORD`, либо интерактивный ввод.

### Примеры

```powershell
$share = "https://files.sberdisk.ru/s/TOKEN"
$pwd = "пароль"
$exe = ".\SberDisk.Cli\bin\Release\net11.0-windows\sberdisk.exe"

& $exe ls $share -p $pwd
& $exe get $share "file.txt" ".\tmp\" -p $pwd
& $exe put $share ".\notes.txt" -p $pwd
```

## Структура решения

```text
SberDisk.Core/     # API, конфиг, credentials, autostart
SberDisk.Fs/       # WinFsp mount + installer helper
SberDisk.App/      # WPF + tray
SberDisk.Cli/      # консоль
installer/         # install.ps1 + Inno Setup
docs/              # архитектура
```

## Ограничения

- Только share-ссылки (без полного логина в аккаунт)
- Удаление файла (`sberdisk rm` / Проводник на RW-диске): `POST /files/delete`. На share-сессии без прав удаления API отвечает 401 (типично для `ViewDownload`); папки, rename и mkdir пока нет
- Скачивание папки архивом не реализовано
