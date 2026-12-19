# ModForge.Server

Samostalni .NET server za TCP veze, svjetove, chunkove, igrače i spremanje
podataka u SQLite. Koristi `ModForge.Core` za zajednički mrežni protokol.
`WorldGen.cs` definira ugovor generatora; konkretni Base generatori nalaze se u
`BaseMod/Server/WorldGen/` i učitavaju se iz serverskog mod DLL-a.
Zahtjevi za chunkove obrađuju se u ograničenom worker redu, odvojeno od globalne
sinkronizacije mrežnih paketa, a promjene blokova koriste lokalni indeks chunk-a.

Build iz korijena repozitorija:

```bash
dotnet build ModForge.Server/ModForge.Server.csproj
```

Serverov build gradi Base serverski plugin u izlazni `Mods/Base/`. Za očekivane
relativne putanje saveova i `settings.json`, pokreni server iz `ModForge.Server/`
direktorija (`dotnet run`), ili prati upute u glavnom README-ju.
