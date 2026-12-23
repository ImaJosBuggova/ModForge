# ModForge.Server

Samostalni .NET server za TCP veze, svjetove, chunkove, igrače i spremanje
podataka u SQLite. Koristi `ModForge.Core` za zajednički mrežni protokol.
`WorldGen.cs` definira ugovor generatora; konkretni Base generatori nalaze se u
`BaseMod/Server/WorldGen/` i učitavaju se iz serverskog mod DLL-a.
Klijent odmah traži cijeli raspon chunkova, a server ga obrađuje postupno u
ograničenom worker redu, počevši od najbližih chunkova. Odgovor sadrži površinske
blokove u skupnim paketima do osam chunkova, koji se dijele kad
bi premašili mrežno ograničenje od 65535 bajtova. Stari pojedinačni zahtjevi
i dalje su podržani; za skupne zahtjeve potrebne su ažurirane verzije klijenta
i servera. Koordinate chunkova bez vidljivih blokova šalju se na kraju područja
u jednom ili više paketa do 5461 koordinate, uz ponovnu provjeru stanja prije
slanja. Dok se područje obrađuje, šalje se i povremena potvrda napretka kako
klijent ne bi prerano ponovio dugi zahtjev. Klijent pri prvom učitavanju najprije
traži manje područje oko igrača, a zatim ostatak odabranog dosega. Površinski
blokovi i njihovo stanje oštećenja čitaju se skupno
za svaki paket, uz istu sinkronizaciju s promjenama svijeta.
Uz površinu se šalje i jedan susjedni unutarnji sloj blokova, uključujući
granice chunkova i već spremljene svjetove. Nakon kopanja novi se sloj šalje
klijentima bez označavanja skrivenih blokova kao površinskih.
Novogenerirani chunk sprema se u jednoj SQLite transakciji s pripremljenim
upitom za blokove, bez pojedinačnog EF praćenja svakog bloka.
Promjene blokova učitavaju samo okolno područje,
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
Mod može dodati tekućinu nasljeđivanjem `ModFluid` i definiranjem `BlockType`
izvora i uređene liste `FlowBlockTypes` (od najvišeg do najnižeg toka).
Server takvu klasu otkriva refleksijom kao i druge blokove. Za svaku razinu
potrebna je odgovarajuća klijentska klasa `IFluidBlock` u aktivnom modu.
Zajednička pravila razine, odabira toka i smjera su u `ModForge.Core.FluidFlow`;
server sprema i potvrđuje stanje, dok klijent privremeno predviđa promjene.

Build iz korijena repozitorija:

```bash
dotnet build ModForge.Server/ModForge.Server.csproj
```

Serverov build gradi Base serverski plugin u izlazni `Mods/Base/`. Za očekivane
relativne putanje saveova i `settings.json`, pokreni server iz `ModForge.Server/`
direktorija (`dotnet run`), ili prati upute u glavnom README-ju.

`settings.json` podržava `TicksPerSecond` (1-120, zadano 20). To je gornja
granica frekvencije ponavljanih paketa istog tipa po konekciji; prečesti paketi
se odbacuju. Zahtjevi za chunkove i obavijesti o njihovu uklanjanju izuzeti su
iz TPS limita; njihovu obradu ograničava red chunk workera. Konfigurirani TPS šalje se klijentu pri prijavi kako bi i klijent
ograničio učestalost transformacija. `/tps` prikazuje prosječan broj prihvaćenih
transformacija igrača u sekundi po online igraču u zadnjoj sekundi te broj
odbačenih paketa.

Server već koristi zaseban listener thread za svaku TCP konekciju. EF Core
konteksti su poolani; svaki prijavljeni igrač zadržava svoj kontekst za praćeni
Player entitet, dok chunk, inventar i simulacijski zadaci koriste kratkoživuće
poolane kontekste. Pozicija igrača sprema se najviše jednom u sekundi i pri
odspajanju. To izbjegava dugotrajno dijeljenje jednog DbContexta s pozadinskim
workerima, što nije thread-safe.
