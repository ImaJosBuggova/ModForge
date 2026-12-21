# ModForge.Client

Glavni .NET/MonoGame DesktopGL klijentski projekt. Sadrži pokretanje igre,
scene, izbornike, unos, prikaz igrača i blokova, chunkove te korisničko sučelje.
Zajedničke mrežne strukture i protokoli nalaze se u `ModForge.Core`.

Video postavke uključuju VSync, koji je zadano uključen i primjenjuje se odmah.
`GUI/BoolInput.cs` pruža ponovno upotrebljivu potvrdnu kućicu za logičke postavke.

Postavljanje i lomljenje blokova te strijele prikazuju se predviđanjem na klijentu;
server ih potvrđuje ili vraća zadnje potvrđeno stanje. Klijent i server moraju biti
iz iste verzije jer predviđanje koristi dodatne mrežne poruke. Modovi za alat mogu
nadjačati `Item.PredictMiningDamage` radi preciznijeg lokalnog prikaza oštećenja;
stvarna šteta i dalje se određuje na serveru.

`Content/` sadrži MonoGame Content Pipeline konfiguraciju i ugrađene resurse.
Klijentski modovi se grade u izlazni `Mods/` direktorij. Build klijenta također
gradi lokalni server i Base klijentski plugin; izvor Base moda je u `BaseMod/`.
Batchirani blokovi terena koriste jeftino, per-kutno ambijentalno zatamnjenje
pri izradi mesh sekcija; susjedni čvrsti blokovi zatamnjuju kutove, uključujući
rubove chunka, dok voda zadržava postojeći izgled.

Iz korijena repozitorija:

```bash
dotnet build ModForge.Client/ModForge.Client.csproj
dotnet run --project ModForge.Client/ModForge.Client.csproj
```
