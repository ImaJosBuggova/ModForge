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

`test_inventory.py` provjerava serverovu opremu, ograničenja stackova, spremanje
i potvrde predviđenih poteza; `test_crafting.py` provjerava mod recepte, vrijeme
izrade i atomske promjene inventara. `InventoryUIProbe/` provjerava tabove,
crafting, klik i povlačenje, predviđanje i usklađivanje poteza te read-only inventar:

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

`PlayerPhysicsProbe/` provjerava sudare na granici neučitanih i LOD chunkova te slanje međupozicije pri skoku na blok:

```bash
dotnet run --project tests/PlayerPhysicsProbe/PlayerPhysicsProbe.csproj -p:BuildBaseMods=false -p:BuildLocalServer=false
```

`FrameRateProbe/` mjeri stvarne neovisne FPS/UPS limite, provjerava prijem
tick-rate i item-drop paketa s istim identifikatorom te testira predviđanje
lomljenja biljke, promjene dnevnog svjetla bez obnove mesha te broj uzoraka i
osvježavanje LOD-a rasvjete pri pomicanju i promjeni render distancea. Test
`active-chunks` provjerava odvojene update/render domete, serverske promjene
izvan update dometa i uklanjanje chunkova izvan oba dosega:

```bash
SDL_VIDEODRIVER=offscreen SDL_AUDIODRIVER=dummy dotnet run --project tests/FrameRateProbe/FrameRateProbe.csproj -p:BuildBaseMods=false -p:BuildLocalServer=false -- 20 120
SDL_VIDEODRIVER=offscreen SDL_AUDIODRIVER=dummy dotnet run --project tests/FrameRateProbe/FrameRateProbe.csproj -p:BuildBaseMods=false -p:BuildLocalServer=false -- 45 30
SDL_VIDEODRIVER=offscreen SDL_AUDIODRIVER=dummy dotnet run --project tests/FrameRateProbe/FrameRateProbe.csproj -p:BuildBaseMods=false -p:BuildLocalServer=false -- packet
SDL_VIDEODRIVER=offscreen SDL_AUDIODRIVER=dummy dotnet run --project tests/FrameRateProbe/FrameRateProbe.csproj -p:BuildBaseMods=false -p:BuildLocalServer=false -- daylight
SDL_VIDEODRIVER=offscreen SDL_AUDIODRIVER=dummy dotnet run --project tests/FrameRateProbe/FrameRateProbe.csproj -p:BuildBaseMods=false -p:BuildLocalServer=false -- shadow-benchmark
SDL_VIDEODRIVER=offscreen SDL_AUDIODRIVER=dummy dotnet run --project tests/FrameRateProbe/FrameRateProbe.csproj -p:BuildBaseMods=false -p:BuildLocalServer=false -- queue
SDL_VIDEODRIVER=offscreen SDL_AUDIODRIVER=dummy dotnet run --project tests/FrameRateProbe/FrameRateProbe.csproj -p:BuildBaseMods=false -p:BuildLocalServer=false -- streaming-stability
SDL_VIDEODRIVER=offscreen SDL_AUDIODRIVER=dummy dotnet run --project tests/FrameRateProbe/FrameRateProbe.csproj -p:BuildBaseMods=false -p:BuildLocalServer=false -- active-chunks
```

`ChunkUpdateProbe/` provjerava ažuriranje oktalnog stabla i grupiranje obnova
mesh sekcija pri postavljanju, uklanjanju i zamjeni blokova te iscrtano kutno
ambijentalno zatamnjenje preko granica sekcija i dijagonalnih chunkova,
uključujući učitavanje i uklanjanje chunkova (zahtijeva grafički prikaz):

```bash
dotnet run --project tests/ChunkUpdateProbe/ChunkUpdateProbe.csproj -p:BuildBaseMods=false -p:BuildLocalServer=false
```

`BlockPlacementProbe/` provjerava spremanje i slanje postavljenog bloka u
gustom chunku te ispisuje vrijeme obrade:

```bash
dotnet run --project tests/BlockPlacementProbe/BlockPlacementProbe.csproj -p:BuildBaseMods=false
```

`WaterFlowProbe/` provjerava širenje i povlačenje vode, granice učitanih chunkova,
ponovno pokretanje, mrežnu interakciju i opterećenje gustog jezera.
`WaterClientProbe/` provjerava glatke površine i spojeve tekućina preko
chunkova, predviđanje, teksturu, sudare i fiziku vode (zahtijeva grafički prikaz):

```bash
dotnet run --project tests/WaterFlowProbe/WaterFlowProbe.csproj
dotnet run --project tests/WaterClientProbe/WaterClientProbe.csproj -p:BuildLocalServer=false
```

`test_network_packets.py` provjerava TCP postavke i format malih i velikih
paketa te klijentske brojače prometa. `InventoryUIProbe/` također provjerava
F5 debug prikaz preko depth buffera, chunk koordinate i ping te izračun FPS/UPS.
`ChunkStreamingProbe/` i `test_chunk_streaming.py` provjeravaju da se prazni
chunkovi ne šalju, da ostaju pretplaćeni za promjene te da otkazivanje zahtjeva
i početno učitavanje prije ostatka područja rade ispravno.
`test_block_interactions.py` uključuje lokalnu provjeru odziva
postavljanja bloka preko stvarne TCP veze.

`NormalMapProbe/` provjerava učitavanje i kvalitetu normal i specular mapa Base
blokova, smjer reljefa te odsjaj i sjene kroz terrain shader (zahtijeva grafički
prikaz, najprije izgradi klijent):

```bash
dotnet build ModForge.Client/ModForge.Client.csproj
dotnet run --project tests/NormalMapProbe/NormalMapProbe.csproj
```
