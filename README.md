# SberDisk CLI

Консольная утилита для работы с **шаринг-ссылками** SberDisk (`files.sberdisk.ru/s/...`): список файлов, скачивание и загрузка.

Стек: **C# / .NET 8**.

## Требования

- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)

## Сборка

```powershell
cd E:\work\sberdisk-client
dotnet build SberDisk.Cli\SberDisk.Cli.csproj -c Release
```

Готовый файл:

```text
SberDisk.Cli\bin\Release\net8.0\sberdisk.exe
```

Запуск без отдельной сборки:

```powershell
dotnet run --project SberDisk.Cli -- <команда> ...
```

## Авторизация

Для ссылок с паролем укажите пароль одним из способов:

1. Флаг `--password` / `-p`
2. Переменная окружения `SBERDISK_PASSWORD`
3. Интерактивный ввод (если пароль не передан)

Примеры ниже используют флаги. Вместо полного URL можно передать только токен ссылки (`RM2p8poryfF2Rqe`).

## Команды

### Справка

```powershell
.\sberdisk.exe --help
```

### Метаданные шаринга

```powershell
.\sberdisk.exe meta "https://files.sberdisk.ru/s/TOKEN" -p "пароль"
```

Пример вывода:

```text
id:        926908
name:      Common
mode:      ViewDownload
link_type: Full
password:  True
expired:   False
```

### Список файлов и папок

```powershell
.\sberdisk.exe ls "https://files.sberdisk.ru/s/TOKEN" -p "пароль"
```

С подпапкой:

```powershell
.\sberdisk.exe ls "https://files.sberdisk.ru/s/TOKEN" -p "пароль" --path "/docs"
```

В JSON:

```powershell
.\sberdisk.exe ls "https://files.sberdisk.ru/s/TOKEN" -p "пароль" --json
```

Пример вывода:

```text
TYPE             SIZE  ID            NAME
file          7.97 Мб  1523342984    AnyDesk_9_7_0.exe
file         50.03 Кб  1523265926    cpp-mcp.bundle

2 item(s)
```

### Скачать файл

По имени:

```powershell
.\sberdisk.exe get "https://files.sberdisk.ru/s/TOKEN" "cpp-mcp.bundle" -p "пароль"
```

По ID:

```powershell
.\sberdisk.exe get "https://files.sberdisk.ru/s/TOKEN" 1523265926 -p "пароль"
```

В указанный файл или каталог:

```powershell
.\sberdisk.exe get "https://files.sberdisk.ru/s/TOKEN" "cpp-mcp.bundle" ".\downloads\cpp-mcp.bundle" -p "пароль"
.\sberdisk.exe get "https://files.sberdisk.ru/s/TOKEN" "cpp-mcp.bundle" ".\downloads\" -p "пароль"
```

Из подпапки шаринга:

```powershell
.\sberdisk.exe get "https://files.sberdisk.ru/s/TOKEN" "report.pdf" ".\out\report.pdf" -p "пароль" --path "/docs"
```

### Загрузить файл

В корень шаринга:

```powershell
.\sberdisk.exe put "https://files.sberdisk.ru/s/TOKEN" ".\local-file.txt" -p "пароль"
```

В папку на шаринге:

```powershell
.\sberdisk.exe put "https://files.sberdisk.ru/s/TOKEN" ".\photo.png" -p "пароль" --path "/images"
```

## Пароль через окружение

```powershell
$env:SBERDISK_PASSWORD = "пароль"
.\sberdisk.exe ls "https://files.sberdisk.ru/s/TOKEN"
.\sberdisk.exe get "https://files.sberdisk.ru/s/TOKEN" "cpp-mcp.bundle" ".\out\"
.\sberdisk.exe put "https://files.sberdisk.ru/s/TOKEN" ".\file.txt"
```

## Типичный сценарий

```powershell
cd E:\work\sberdisk-client
dotnet build SberDisk.Cli\SberDisk.Cli.csproj -c Release
$exe = ".\SberDisk.Cli\bin\Release\net8.0\sberdisk.exe"
$share = "https://files.sberdisk.ru/s/TOKEN"
$pwd = "пароль"

& $exe ls $share -p $pwd
& $exe get $share "cpp-mcp.bundle" ".\tmp\" -p $pwd
& $exe put $share ".\tmp\notes.txt" -p $pwd
& $exe ls $share -p $pwd
```

## Ограничения текущей версии

- Работает с **share-ссылками**, не с полным входом в аккаунт SberDisk.
- Скачивание **папок целиком** пока не реализовано (только отдельные файлы).
- Загрузка папок рекурсивно пока не реализована (только один файл за вызов).
- Права зависят от режима ссылки (просмотр / скачивание / загрузка).

## Структура проекта

```text
SberDisk.Cli/
  Program.cs                      # разбор команд CLI
  ShareLink.cs                    # разбор URL/токена
  Api/
    SberDiskShareClient.cs        # HTTP-клиент API
    Models.cs                     # модели ответов
```
