# The list of common passwords

`common-passwords.txt` is a part of a file from [SecLists](https://github.com/danielmiessler/SecLists). The API's build includes it, and `CommonPasswords.cs` reads it.

| | |
|---|---|
| Source | [`Passwords/Common-Credentials/xato-net-10-million-passwords-1000000.txt`](https://github.com/danielmiessler/SecLists/blob/2026.2/Passwords/Common-Credentials/xato-net-10-million-passwords-1000000.txt) |
| Version | Tag `2026.2`, commit `145f1f45ba7bc5fd6b3966d3a79bf95654deb20e`, read on 2026-12-26 |
| SHA-256 of the source | `424a3e03a17df0a2bc2b3ca749d81b04e79d59cb7aeec8876a5a3f308d0caf51` |
| SHA-256 of our file | `afff086afc4e166f0ed9c0763b547021a71070253a6a252f6440b3a5ac7a7001` |
| Entries | 46,296 of 1,000,000: every line with at least 12 characters, unchanged and in the same order |

Shorter passwords are refused anyway. To make the file again from the source:

```bash
LC_ALL=C awk 'length($0) >= 12' xato-net-10-million-passwords-1000000.txt > common-passwords.txt
```

The project's licence, which must stay with the copy:

```text
MIT License

Copyright (c) 2018 Daniel Miessler

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```
