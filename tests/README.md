# Testovi

Ovaj direktorij sadrži Python integracijske testove i male .NET probe za
klijentski/server-side mod loading. Python testovi pokreću buildove i testne
servere u privremenim direktorijima.

Pokreni cijeli skup iz korijena repozitorija:

```bash
python -m unittest discover -s tests -v
```

`BaseModProbe/` provjerava otkrivanje Base tipova, stabla preko granica chunka
te registraciju sjekire i drvenih blokova. `PlayerVisualProbe/` provjerava
serverovu vizualnu/sinkronizacijsku logiku. Pomoćne `.cs` datoteke koje Python
testovi kompajliraju nalaze se izravno u ovom direktoriju.

`ShovelProbe/` provjerava registraciju lopate i kategorije blokova:

```bash
dotnet run --project tests/ShovelProbe/ShovelProbe.csproj
```

`DurabilityProbe/` provjerava migraciju, serijalizaciju, spremanje i trošenje alata
pri rudarenju i borbi. `ItemIconProbe/` provjerava 3D ikone lopate, mača i sjekire
(zahtijeva grafički prikaz).

`test_inventory.py` provjerava serverovu opremu, ograničenja stackova i spremanje;
`InventoryUIProbe/` provjerava otvaranje, klik, povlačenje i read-only inventar:

```bash
SDL_VIDEODRIVER=offscreen SDL_AUDIODRIVER=dummy dotnet run --project tests/InventoryUIProbe/InventoryUIProbe.csproj -p:BuildBaseMods=false -p:BuildLocalServer=false
```

`ModsMenuProbe/` provjerava retke, uključivanje modova i navigaciju (zahtijeva
grafički prikaz). `ModActivationProbe/` provjerava trajno stanje, cacheove i
učitavanje na serveru. Najprije izgradite klijenta i njegove osnovne modove:

```bash
dotnet build ModForge.Client/ModForge.Client.csproj
dotnet run --project tests/ModsMenuProbe/ModsMenuProbe.csproj -p:BuildBaseMods=false -p:BuildLocalServer=false
dotnet run --project tests/ModActivationProbe/ModActivationProbe.csproj -p:BuildBaseMods=false -p:BuildLocalServer=false
```

`PlayerPhysicsProbe/` provjerava da se igrač ne može kretati kroz blok pri većem pomaku u jednom okviru:

```bash
dotnet run --project tests/PlayerPhysicsProbe/PlayerPhysicsProbe.csproj -p:BuildBaseMods=false -p:BuildLocalServer=false
```

`ChunkUpdateProbe/` provjerava ažuriranje oktalnog stabla i mreže chunka pri
postavljanju, uklanjanju i zamjeni blokova (zahtijeva grafički prikaz):

```bash
dotnet run --project tests/ChunkUpdateProbe/ChunkUpdateProbe.csproj -p:BuildBaseMods=false -p:BuildLocalServer=false
```

`BlockPlacementProbe/` provjerava spremanje i slanje postavljenog bloka u
gustom chunku te ispisuje vrijeme obrade:

```bash
dotnet run --project tests/BlockPlacementProbe/BlockPlacementProbe.csproj -p:BuildBaseMods=false
```
