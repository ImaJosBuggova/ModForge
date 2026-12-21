# ModForge.Server

Samostalni .NET server za TCP veze, svjetove, chunkove, igrače i spremanje
podataka u SQLite. Koristi `ModForge.Core` za zajednički mrežni protokol.
`WorldGen.cs` definira ugovor generatora; konkretni Base generatori nalaze se u
`BaseMod/Server/WorldGen/` i učitavaju se iz serverskog mod DLL-a.
Zahtjevi za chunkove obrađuju se u ograničenom worker redu, odvojeno od globalne
sinkronizacije mrežnih paketa. Promjene blokova učitavaju samo okolno područje,
a collision cache se osvježava samo kad se blok postavi ili ukloni.
TCP veze koriste `TCP_NODELAY`, a paketi se šalju kao jedan zapis radi manjeg
kašnjenja interakcija bez promjene mrežnog formata.
Serverski modovi mogu definirati recepte nasljeđivanjem `Recipe`; server ih
učitava refleksijom i autoritativno dovršava crafting nakon zadanog vremena.

Base voda (`base:water`) je izvor koji server postupno širi prema dolje i
postrance po čvrstoj podlozi. Uklanjanjem izvora tok se postupno povlači.
Simuliraju se samo chunkovi poslani povezanim igračima; stanje se sprema i
nastavlja nakon ponovnog učitavanja. Generatori zasad ne stvaraju prirodnu vodu.
Velika jezera još nisu optimizirana niti testirana za proizvodnu upotrebu.

Build iz korijena repozitorija:

```bash
dotnet build ModForge.Server/ModForge.Server.csproj
```

Serverov build gradi Base serverski plugin u izlazni `Mods/Base/`. Za očekivane
relativne putanje saveova i `settings.json`, pokreni server iz `ModForge.Server/`
direktorija (`dotnet run`), ili prati upute u glavnom README-ju.
