# Third-party parts

| Part | What for | Licence |
|---|---|---|
| [7-Zip 26.06](https://www.7-zip.org) © 1999-2026 Igor Pavlov | the engine that packs and unpacks (`7z.exe`, `7z.dll`, and `7z.sfx` in self-extracting archives, unchanged from the official x64 build) | GNU LGPL 2.1 or later, parts BSD 3-clause and BSD 2-clause, the RAR code with the unRAR licence restriction: `third_party/7zip/License.txt` (`LICENSE-7-Zip.txt` beside the program) |
| [Font Awesome Free 6.7.2](https://fontawesome.com) © Fonticons, Inc. | icons | fonts: SIL OFL 1.1, `fonts/LICENSE-FontAwesome.txt` |
| [Inter](https://rsms.me/inter/) © The Inter Project Authors | letters on the icons (`assets`), drawn into the pictures | SIL OFL 1.1 |
| RAR samples of [rarfile](https://github.com/markokr/rarfile) © Marko Kreen | only in the tests (`tests/samples`), not in the program | ISC, `tests/samples/LICENSE-rarfile.txt` |

The source code of 7-Zip: https://github.com/ip7z/7zip/releases/tag/26.06

The unRAR restriction: the code for RAR may be used to unpack RAR archives. It must not be used to develop a RAR (WinRAR) compatible archiver, so ArtCore Archive unpacks RAR and does not create it.
