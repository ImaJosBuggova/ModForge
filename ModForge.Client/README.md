# ModForge.Client

Glavni .NET/MonoGame DesktopGL klijentski projekt. Sadrži pokretanje igre,
scene, izbornike, unos, prikaz igrača i blokova, chunkove te korisničko sučelje.
Zajedničke mrežne strukture i protokoli nalaze se u `ModForge.Core`.

`Content/` sadrži MonoGame Content Pipeline konfiguraciju i ugrađene resurse.
Klijentski modovi se grade u izlazni `Mods/` direktorij. Build klijenta također
gradi lokalni server i Base klijentski plugin; izvor Base moda je u `BaseMod/`.

Iz korijena repozitorija:

```bash
dotnet build ModForge.Client/ModForge.Client.csproj
dotnet run --project ModForge.Client/ModForge.Client.csproj
```
