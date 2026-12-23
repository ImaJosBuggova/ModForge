# ModForge.Client

Glavni .NET/MonoGame DesktopGL klijentski projekt. Sadrži pokretanje igre,
scene, izbornike, unos, prikaz igrača i blokova, chunkove te korisničko sučelje.
Zajedničke mrežne strukture i protokoli nalaze se u `ModForge.Core`.

Video postavke uključuju VSync, koji je zadano uključen i primjenjuje se odmah.
Anti-aliasing nudi isključeno i MSAA 2x/4x/8x samo kad ih grafički uređaj
podržava; promjena se primjenjuje odmah na 3D prikaz i sprema u postavke.
`GUI/BoolInput.cs` pruža ponovno upotrebljivu potvrdnu kućicu za logičke postavke.
Ambient occlusion može se uključiti ili isključiti u Video postavkama; postojeći
chunkovi postupno osvježavaju mesh. High koristi izvorne teksture moda.

F5 u igri uključuje ili isključuje debug prikaz položaja igrača, smjera kamere
(yaw/pitch u stupnjevima), koordinata chunka, broja potvrđenih/zatraženih
chunkova unutar većeg od render i update distancea (uključujući prazne), FPS-a,
klijentskog UPS-a, server RTT pinga te mrežnog downloada i
uploada u KiB/s. Mrežne brzine broje dovršene pakete i njihova zaglavlja, bez
TCP/IP overheada; vrijednosti se osvježavaju otprilike jednom u sekundi.
Ping zahtijeva podršku servera iste verzije; bez odgovora prikazuje se N/A.
F5 prikazuje broj chunkova koji se crtaju (terrain mesh u vidnom polju ili
nebatchirani blokovi) i broj chunkova s površinskim blokovima unutar update distancea,
te zauzeće VRAM-a cijelog GPU-a kad ga driver podržava; inače prikazuje N/A.
Oba brojača chunkova isključuju prazne chunkove, uključujući one iz kojih je
uklonjen zadnji blok. Ne radi se o zauzeću VRAM-a samo ovog procesa. Podržani su
NVIDIA OpenGL `GL_NVX_gpu_memory_info` i Linux AMD Mesa s dostupnim DRM VRAM
brojačima i jednoznačno prepoznatim GPU-om.
`Drawing chunks` broji vidljive meshove, a `Updating chunks` chunkove s barem
jednim serverovim površinskim blokom unutar update dometa koji su u vidnom polju kamere
ili unutar 2 chunka od igrača.
Chunkovi samo s dubinskim blokovima ne ažuriraju lokalne komponente, ali se
njihovi blokovi zadržavaju za prikaz i rudarenje. Brojevi zato ne
moraju biti jednaki čak ni kada su obje udaljenosti jednake.
Gameplay > Update distance (zadano 15 chunkova) zasebno određuje domet lokalnog ažuriranja blokova
i predviđanja tekućina; serverove promjene i dalje se primaju izvan tog dometa.
Server unutar te udaljenosti šalje samo chunkove u pogledu kamere (stožac nešto
širi od vidnog polja) i do 2 chunka oko igrača, a ostale tek kad se igrač okrene
prema njima, pa se pri brzom okretu mogu kratko pojaviti naknadno. Već poslani
chunkovi ostaju učitani dok su u dometu. Klijent i server moraju biti iste verzije.
Loading screen čeka chunkove u početnom pogledu do udaljenosti 12, uključujući
njihovu pripremu za prikaz; veće udaljenosti nastavljaju se učitavati nakon ulaska.
F5 `Chunks ready/needed` broji primljene chunkove (i prazne) naspram primljenih
i onih u pogledu koji se još čekaju.
Geometrija chunk meshova gradi se paralelno na više jezgri (do 8 sekcija odjednom);
teksture, GPU bufferi i draw pozivi ostaju na glavnoj dretvi. Zato modovi u
`ChunkTint` i `GetChunkVertices` ne smiju mijenjati dijeljeno stanje.
Chunkovi se učitavaju do veće od render i update udaljenosti, ne crtaju se
izvan render distancea te se uklanjaju iz memorije izvan oba dosega. Server
simulira pretplaćene chunkove, pa veći update distance može proširiti i
serversku simulaciju.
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
Server šalje chunkove u velikim paketima (do 255 chunkova ili 64 KB po paketu, grupe od 64 po upitu), a najmanja render/update udaljenost je 12.
Chunkovi do polovice render distancea (najmanje 2 chunka) ostaju u punom detalju. Ostatak raspona do
render distancea dijeli se u dva jednaka praga za ćelije 2³ i 4³
blokova (najgrublji nivo je 4³). Dok je chunk grubi LOD, igrač ga tretira kao zid da server ne odbije kretanje. Pri
udaljavanju se degradacija odgađa za jedan chunk. U ćeliji se zadržava
zauzetost i najčešći vidljivi tip površinskog bloka. Grubi LOD služi samo za
prikaz: ne sudjeluje u sudarima, rudarenju ni simulaciji, a pri približavanju
server šalje precizniji snapshot koji zamjenjuje prethodni mesh. Promjena render
distancea ponovno primjenjuje LOD; udaljeniji update chunkovi izvan render
distancea ostaju puni radi lokalnog ažuriranja.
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
Server ne šalje prazne chunkove ni popis njihovih koordinata: klijent ih
potvrđuje nakon uspješnog završetka zahtjeva za područje. Prazne pozicije prate
se samo koordinatama; objekt chunka nastaje ako u njih stigne blok. Server
zadržava pretplatu kako bi stigle naknadne promjene i voda mogla ući u prazno
područje. Chunkovi s potrebnim dubinskim blokovima i dalje se šalju. Klijent i
server moraju biti iz iste verzije zbog promjene protokola učitavanja.
Blokovi ostalih chunkova stvaraju se postupno tijekom
učitavanja umjesto odjednom pri primitku paketa.
Kod generiranja područja dubinski se blokovi šalju samo uz poznatu površinu;
kad se susjedna površina generira kasnije, nedostajuća dubina šalje se naknadno.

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
