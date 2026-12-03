# SberDisk Drive — архитектура

## Цель

Windows-приложение монтирует шаринг-ссылки SberDisk как диски с буквами. I/O идёт онлайн в API SberDisk через WinFsp.

## Проекты

| Проект | Назначение |
|---|---|
| `SberDisk.Core` | HTTP API, ConnectionStore, Credential Manager, автозапуск |
| `SberDisk.Fs` | WinFsp filesystem + MountManager + установка WinFsp |
| `SberDisk.App` | WPF + трей + окно настроек |
| `SberDisk.Cli` | Консольный клиент поверх Core |

## Потоки

1. Старт приложения → mutex → проверка WinFsp → mount всех AutoConnect.
2. Трей: белый = все OK; красный = нет подключений или есть ошибка.
3. Клик по трею → Settings.
4. Add/Edit → probe API → Credential Manager + connections.json → mount.
5. Explorer → WinFsp callbacks → `SberDiskShareClient` (list/read/upload/delete).

## Данные

- Конфиг: `%AppData%\SberDisk\connections.json` (без паролей).
- Пароли: Windows Credential Manager, target `SberDisk/share/{token}`.
- Логи (резерв): `%LocalAppData%\SberDisk\logs\`.

## Права

- `ViewDownload` / без Upload → диск ReadOnly.
- Writable share → создание/запись файла через upload API при закрытии файла.
- Удаление файла → `POST https://apigw.sberdisk.ru/files/delete` body `{ fileIds }`, с `Shared-Link-Token` и при наличии `Authorization: Bearer` из `check-password`. Если JWT шары не авторизует delete (часто `ViewDownload`), сервер возвращает 401.

## Установка

См. [`installer/install.ps1`](../installer/install.ps1) и [`installer/SberDiskDrive.iss`](../installer/SberDiskDrive.iss).
