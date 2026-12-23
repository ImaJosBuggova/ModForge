# ModForge.Client

Glavni .NET/MonoGame DesktopGL klijentski projekt. Sadrži pokretanje igre,
scene, izbornike, unos, prikaz igrača i blokova, chunkove te korisničko sučelje.
Zajedničke mrežne strukture i protokoli nalaze se u `ModForge.Core`.

Video postavke uključuju VSync, koji je zadano uključen i primjenjuje se odmah.
`GUI/BoolInput.cs` pruža ponovno upotrebljivu potvrdnu kućicu za logičke postavke.
Ambient occlusion može se uključiti ili isključiti u Video postavkama; postojeći
chunkovi postupno osvježavaju mesh. High koristi izvorne teksture moda.

F5 u igri uključuje ili isključuje debug prikaz položaja igrača, smjera kamere
(yaw/pitch u stupnjevima), koordinata chunka, broja primljenih/zatraženih
chunkova unutar trenutnog render distancea (uključujući prazne), FPS-a,
klijentskog UPS-a, server RTT pinga te mrežnog downloada i
uploada u KiB/s. Mrežne brzine broje dovršene pakete i njihova zaglavlja, bez
TCP/IP overheada; vrijednosti se osvježavaju otprilike jednom u sekundi.
Ping zahtijeva podršku servera iste verzije; bez odgovora prikazuje se N/A.
Video postavke nude `Max FPS` (30, 60 ili 120; zadano 120), a Gameplay
postavke `Max client UPS` (20, 30 ili 45; zadano 30). Starije vrijednosti UPS-a
zaokružuju se na najbližu ponuđenu. F5 prikazuje stvarni FPS i UPS. Uključeni
VSync može dodatno ograničiti broj sličica; renderiranje i update i dalje dijele
glavnu dretvu pa se pod opterećenjem njihove stvarne brzine mogu smanjiti.
Klijent ne šalje transformacije češće od UPS limita ni od TPS-a koji server
pošalje pri prijavi.
Dnevna svjetlost mijenja se u shaderu bez ponovne izrade chunk meshova.
Promijenjene mesh sekcije obnavljaju se postupno prije renderiranja; shadow pass
ne obnavlja sve odjednom. Dok red traje, sjene se mogu kratko osvježavati.
Promjene blokova i bliža rasvjeta imaju prednost pred starijim obnovama mesha;
postavljanje baklje predviđa se lokalno i vraća ako ga server odbije.
Primanje mrežnih paketa ograničeno je redom s povratnim pritiskom kako sporo
renderiranje ne bi neograničeno gomilalo podatke. Male oscilacije oko granice
chunka ne pokreću ponovno učitavanje.
Rasvjeta terena koristi render distance: blizu igrača računa se po bloku, a
dalje se uzorci dijele u sve većim grupama, do jednog uzorka po chunku na rubu
dosega. Prijelazi LOD-a postupno osvježavaju mesh; udaljena rasvjeta je
približna i može izgubiti male izvore ili detalje sjena.
Video > Display nudi rezoluciju i Windowed, Borderless ili Fullscreen.
Borderless koristi rezoluciju radne površine. Na Linuxu se GPU može odabrati
među dostupnim PCI uređajima; promjena zahtijeva ponovno pokretanje. Izbornik
prikazuje i stvarni aktivni OpenGL renderer jer odabir ovisi o driveru i
postavkama sustava. Na drugim sustavima GPU odabire operacijski sustav.

U Multiplayer izborniku opcija `Local stress test` pokreće broj simuliranih
klijenata zadan u polju `Bot count` (1-200, zadano 200), samo prema loopback
adresi (`127.0.0.1` ili `::1`).
Svaki klijent šalje kretanje svakih 100 ms i pokušaj postavljanja bloka svake
dvije sekunde; pokušaji su namjerno izvan dosega kako test ne bi mijenjao svijet.
Spajanje je raspoređeno kroz 10 sekundi, a gumb za zaustavljanje zatvara sve
simulirane veze. Test može ostaviti zapise igrača u lokalnoj serverskoj bazi.

Postavljanje i lomljenje blokova te strijele prikazuju se predviđanjem na klijentu;
server ih potvrđuje ili vraća zadnje potvrđeno stanje. Klijent i server moraju biti
iz iste verzije jer predviđanje koristi dodatne mrežne poruke. Modovi za alat mogu
nadjačati `Item.PredictMiningDamage` radi preciznijeg lokalnog prikaza oštećenja;
stvarna šteta i dalje se određuje na serveru.
Premještanje inventarskih predmeta također se prikazuje odmah. Server potvrđuje
svaki potez vlastitim stanjem, a klijent na njega ponovno primjenjuje kasnije
nepotvrđene poteze samo ako su uključeni predmeti nepromijenjeni. Server također
odbija potez ako su predmeti u međuvremenu promijenjeni. Ako potvrda ne stigne
deset sekundi, prikazuje se zadnje
potvrđeno stanje i novi potezi čekaju potvrdu; inventarsko predviđanje zahtijeva
server iste verzije.
Modovi mogu nadjačati `Item.HeldRotation` za orijentaciju modela u ruci;
rotacija ne mijenja inventarsku ikonu.

`Content/` sadrži MonoGame Content Pipeline konfiguraciju i ugrađene resurse.
Klijentski modovi se grade u izlazni `Mods/` direktorij. Build klijenta također
gradi lokalni server i Base klijentski plugin; izvor Base moda je u `BaseMod/`.
Batchirani blokovi terena koriste jeftino, per-kutno ambijentalno zatamnjenje
pri izradi mesh sekcija; susjedni čvrsti blokovi zatamnjuju kutove, uključujući
rubove chunka, dok voda zadržava postojeći izgled.
Prazni primljeni chunkovi prate se samo koordinatama; objekt chunka nastaje ako
u njih stigne blok. Blokovi ostalih chunkova stvaraju se postupno tijekom
učitavanja umjesto odjednom pri primitku paketa.

Tekućine moda su refleksijom učitani blokovi koji implementiraju `IFluidBlock`,
uz `IsFluid`, `IsTransparent` i nečvrstu koliziju. `FluidId` mora biti jednak
za izvor i sve razine iste tekućine; `FlowLevel` je 0 za izvor, a
`MaxFlowLevel` i `FlowBlockType(level)` moraju odgovarati serverskoj listi.
Batchirani blokovi koriste taj podatak za visinu i usmjeravanje teksture.
Klijent predviđa širenje samo u učitanim chunkovima; nepotvrđene promjene
poništavaju se nakon tri sekunde, a serverove promjene imaju prednost.

Iz korijena repozitorija:

```bash
dotnet build ModForge.Client/ModForge.Client.csproj
dotnet run --project ModForge.Client/ModForge.Client.csproj
```
