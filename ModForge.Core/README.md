# ModForge.Core

Zajednička .NET biblioteka koju koriste klijent i server. Sadrži mrežne pakete,
serijalizaciju, protokolarne definicije, postavke svijeta, ID-jeve itema i
zajedničke pomoćne tipove. Ne pokreće se samostalno.

Promjene mrežnih tipova ovdje obično zahtijevaju odgovarajuće izmjene i na
klijentu i na serveru. Projekt se gradi zajedno s njima ili zasebno:

```bash
dotnet build ModForge.Core/ModForge.Core.csproj
```
