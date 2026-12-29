# ArtCore Archive

Архиватор для Windows. Программа семейства ArtCore, рядом с Client, Player, Music, Convert, Sound, Browser и Notepad.

*An archiver for Windows. English below.*

![Светлая тема](docs/light.png)

![Тёмная тема](docs/dark.png)

![Просмотр справа](docs/look.png)

![Новый архив](docs/create.png)

![Ход работы](docs/progress.png)

## Возможности

- **Открывает** RAR (и RAR 5), 7z, ZIP, TAR, GZ, BZ2, XZ, ZST, ISO, CAB, WIM, ARJ, LZH, RPM, DEB и другие. `backup.tar.gz` открывается сразу как одна папка.
- **Создаёт** 7z и ZIP: пять уровней сжатия, пароль (AES-256), в 7z можно скрыть и имена файлов, разбивка на части.
- **Меню Проводника**: «Извлечь сюда», «Извлечь в свою папку», «Проверить архив», «Добавить в архив…», «Сжать в ZIP», «Сжать в 7z». Работает и с несколькими выбранными файлами. В Windows 11 оно в разделе «Показать дополнительные параметры».
- **Мышью в обе стороны**: архив или файлы в окно, файлы из окна в Проводник.
- **Части архива**: откройте любую, программа найдёт первую.
- **Просмотр справа**: картинки, текст, код и NFO прямо в окне.
- **Правка внутри архива**: откройте файл, измените и сохраните, программа предложит обновить его в архиве. Перед запуском программ и сценариев спрашивает.
- **Сохранённые пароли**: программа пробует их сама. На диске они зашифрованы Windows.
- **Профили**: формат, сжатие и пароль под одним именем, есть и в меню Проводника.
- **Преобразование** RAR и других в 7z или ZIP, можно сразу несколько.
- **Архив-программа** `.exe`, которая распаковывает себя сама; каждый файл в отдельный архив; контрольные суммы CRC32 и SHA-256.
- **Умная распаковка**: если в архиве уже есть папка, вторая вокруг неё не создаётся.
- **Поиск** по всему архиву, дерево папок, недавние архивы, столбец «Сжатие».
- **Добавить, переименовать и удалить** файлы и папки в готовом 7z, ZIP или TAR.
- **Ход работы**: скорость, сколько осталось, пауза и отмена. После отмены не остаётся недописанных файлов, старый архив с тем же именем цел.
- **Имена в старых ZIP** (кодировки DOS и Windows): меню «⋮» → «Кодировка имён».
- Светлая и тёмная темы, русский и английский, обновление из программы, портативная версия.

RAR программа только распаковывает: создавать RAR по лицензии может только WinRAR.

| Клавиши | |
|---|---|
| `Ctrl+O`, `Ctrl+N` | открыть, новый архив |
| `Ctrl+E`, `Ctrl+Shift+E` | извлечь, извлечь в… |
| `Enter`, `Backspace` | открыть, на уровень вверх |
| `Ctrl+F` | поиск |
| `F2`, `Ctrl+Shift+N` | переименовать, новая папка |
| `F3` | просмотр справа |
| `Ctrl+T`, `Ctrl+I` | проверить, сведения |

## In English

- **Opens** RAR (RAR 5 too), 7z, ZIP, TAR, GZ, BZ2, XZ, ZST, ISO, CAB, WIM, ARJ, LZH, RPM, DEB and more. `backup.tar.gz` opens as one folder.
- **Creates** 7z and ZIP: five levels, a password (AES-256), 7z can hide the names of files too, splitting into parts.
- **Explorer's menu**: Extract here, Extract to its own folder, Test, Add to an archive, Compress to ZIP or 7z, also for several files. In Windows 11 it is under "Show more options".
- **Drag and drop** both ways, view of a file without unpacking the archive, search, adding and deleting files, pause and cancel, names of old ZIPs in DOS and Windows encodings.
- Preview of pictures, text and NFO, editing files inside of an archive, remembered passwords (encrypted by Windows), profiles, converting RAR and others to 7z or ZIP, self-extracting `.exe`, one archive for each file, CRC32 and SHA-256, no extra folder around an archive that brings its own.
- Light and dark theme, Russian and English, updates from the program, a portable version.

RAR is only unpacked: by its licence only WinRAR may create it.

## Build

`build.bat` on Windows with the .NET SDK 8 and Inno Setup 6. Tests of the core, also on Linux with `7zip` and `7zip-rar`: `dotnet run -c Release --project tests/Core.Tests`.

Passwords are given to the engine through its input, never in the command line.

Licence: GNU GPL v3. The engine is [7-Zip](https://www.7-zip.org) by Igor Pavlov, see [THIRD-PARTY.md](THIRD-PARTY.md).
