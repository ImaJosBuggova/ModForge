# ModForge

ModForge je prototip multiplayer 3D igre sa svijetom od blokova. Klijent koristi
MonoGame DesktopGL, a zasebni server generira chunkove, prihvaća TCP veze i sprema
svijet i podatke igrača u SQLite. Projekt je još u ranoj fazi razvoja.

Cilj je stvoriti „the ultimate sandbox experience”: spoj svijeta od blokova
nadahnutog Minecraftom, proširivosti po uzoru na Factorio u kojoj je sav sadržaj
u modovima te igrača koji nakon odjave ostaju spavati u svijetu, po uzoru na ARK.
To je vizija projekta, a ne opis trenutačno dovršenih mogućnosti.

## Struktura

- `ModForge.Client` — MonoGame klijent: izbornici, kamera, unos, igrač, fizika,
  prikaz blokova, chunkovi i osnovni HUD.
- `ModForge.Server` — konzolni server, generatori svijeta, upravljanje igračima
  i SQLite baza za svaki save.
- `ModForge.Core` — zajednički mrežni paketi, serijalizacija i konfiguracija.
- `BaseMod` — klijentski i serverski Base plugin, teksture i generatori svijeta.
- `tests` — integracijski testovi servera, sinkronizacije i borbe.
- `.vscode` — konfiguracije za build i debug klijenta i servera.

## Zahtjevi

- .NET 10 SDK za build i pokretanje iz izvornog koda.
- Za klijenta: grafička sesija i podrška za DesktopGL/OpenGL, SDL2 i OpenAL.
- Font **Orbitron** dostupan MonoGame content builderu. Definiran je u
  `ModForge.Client/Content/Orbitron.spritefont`, ali datoteka fonta nije dio
  repozitorija. Bez fonta build klijenta može završiti greškom.
- Python 3 za integracijski test.

Na Arch Linuxu SDK i uobičajene grafičke ovisnosti mogu se instalirati s:

```bash
sudo pacman -S dotnet-sdk sdl2 openal mesa
```

Provjeri verziju s `dotnet --list-sdks`. Instaliraj Orbitron zasebno u
korisnički ili sistemski direktorij fontova i osvježi cache pomoću `fc-cache -f`.
`fc-match Orbitron` može pomoći pri provjeri, ali build je konačna provjera da
ga MonoGame može pronaći. Prvi build također vraća NuGet pakete i MonoGame
content alate iz `ModForge.Client/.config/dotnet-tools.json`.

## Pokretanje

Iz korijena repozitorija pokreni server u prvom terminalu:

```bash
cd ModForge.Server
dotnet run
```

Odaberi postojeći save ili `N`, unesi naziv novog savea i odaberi jedan od
ponuđenih generatora (`BaseWorldGen`, `FlatWorldGen` ili `SingleBlockGen`). Novi server prema
zadanim postavkama sluša TCP port **7777** na svim mrežnim sučeljima. Konfiguracija
`settings.json` nalazi se u trenutačnom radnom direktoriju servera:

```json
{
  "Port": 7777
}
```

Datoteka se stvara pri prvom pokretanju ako ne postoji. Ako je već imaš, provjeri
da `Port` nije `0` i da odgovara portu klijenta. Promjenu porta napravi prije
pokretanja servera. U konzoli servera `/quit` zaustavlja server; ostali neprazni
redci šalju se povezanim klijentima kao poruke.

U drugom terminalu pokreni klijent:

```bash
cd ModForge.Client
dotnet run
```

Unesi ime u glavnom izborniku. Za **Multiplayer** zatim unesi IP adresu servera
i port te klikni **Connect**. Za lokalni server zadane vrijednosti su `127.0.0.1`
i `7777`. Ime se koristi i u singleplayeru te se sprema u postavke.
**Mods** prikazuje trenutačno učitane klijentske modove; izbornik ne instalira
niti uklanja modove.
Za **Singleplayer** nije potrebno ručno pokrenuti server: odaberi postojeći
svijet ili napravi novi, a klijent će pokrenuti lokalni server. Iz pauze odaberi
**Exit world** za spremanje i povratak na popis svjetova. Build klijenta također
gradi lokalni server. U razvojnom projektu svjetovi se nalaze u
`ModForge.Server/Saves`, a u objavljenoj verziji unutar korisničkog
konfiguracijskog direktorija u `ModForge/Saves`.
Pokretanje iz drugih radnih direktorija mijenja lokaciju relativnih direktorija
`Saves`, `Mods` i datoteke `settings.json`.

Ovo je razvojni prototip: nema autentikacije ni enkripcije i provjere kretanja
nisu potpuna zaštita od varanja. Koristi ga samo na pouzdanoj mreži, ne izlaži
ga javnom internetu.

## Što radi

- Klijent ima multiplayer izbornik, prikaz svijeta, blokovske modele drugih
  igrača i HUD sa zdravljem, nišanom i hotbarom.
- WASD pomiče igrača, lijevi Shift služi za trčanje, miš mijenja smjer pogleda,
  Space služi za skok, a lijevi klik napada igrača pod nišanom. Brojke 1–0 i
  kotačić odabiru slot hotbara. Prazna ruka, mač i luk prikazuju se u prvom licu.
  Desni klik praznom rukom liječi igrača pod nišanom za 4 healtha, do maksimuma.
  Implementirane su gravitacija i osnovni sudari s blokovima. Neki dodatni
  unosi definirani su u `InputManager`, ali još nemaju potpunu funkcionalnost.
- Escape otvara izbornik u igri. Postavke su dostupne i u glavnom izborniku:
  moguće je promijeniti osjetljivost miša i tipke za kretanje, skok, trčanje i
  napad. Odabir već zauzete tipke zamjenjuje postojeću dodjelu; Escape otkazuje
  promjenu. Postavke se spremaju u `ModForge/client-settings.json` unutar
  korisničkog konfiguracijskog direktorija (`~/.config` na Linuxu, odnosno
  `$XDG_CONFIG_HOME` ako je postavljen). Izbornik zaustavlja lokalno upravljanje,
  ali multiplayer svijet, fizika i mrežna komunikacija nastavljaju raditi.
- Enter otvara chat; Enter šalje poruku, a Escape otkazuje unos. Serverova
  konzola šalje običan tekst svim igračima. Operator može u chatu koristiti
  `/help`, `/time get` i `/time set <vrijednost>`. Vrijednost je broj minuta od
  ponoći (`0` do `1439`) ili `day`, `noon`, `night`, `midnight`: primjerice,
  `/time set 0` je ponoć, a `/time set 720` podne. Iste naredbe
  dostupne su u serverovoj konzoli; `/op <ime>` ondje dodjeljuje operatora.
  Operatori se spremaju u `operators.json` pojedinog svijeta; lokalni
  singleplayer igrač automatski je operator.
- Server po potrebi stvara chunkove veličine 16 i sprema ih sa svojim blokovima
  u `Saves/<naziv>/data.db`. Odabrani generator zapisan je u `.worldgen`
  datoteci uz bazu.
- Server upravlja ciklusom dana i noći koji traje 24 stvarne minute: svaka
  stvarna sekunda odgovara jednoj minuti u igri. Vrijeme se sinkronizira svim
  igračima i sprema po svijetu. Nebo, sunce, mjesec i osvjetljenje
  mijenjaju se s vremenom; vrijeme ne prolazi dok je server ugašen.
- Vrijeme može biti vedro ili kišovito. Operator u chatu ili konzoli koristi
  `/weather get`, `/weather set rain` i `/weather set clear`. Odabrano vrijeme
  sprema se uz svijet i ostaje dok se ne promijeni; kiša zasad prolazi kroz
  skloništa.
- Base mod dodaje alat za pregled blokova, sat, signal za slanje pozicije, mač,
  luk i strijele. Lijevi klik mačem nanosi 7 štete, praznom rukom 4, a lukom 6.
  Luk troši jednu strijelu po hicu i ima doseg 25 blokova; pogodak se provjerava
  trenutačno na serveru, dok je let strijele vizualni prikaz. Novi igrači dobivaju
  opremu pri stvaranju inventara; u postojećem svijetu operator je može dodati
  naredbama `/give base:sword`, `/give base:bow` i `/give base:arrow 20`.
- Blok u hotbaru postavlja se desnim klikom na postojeći blok; držanje lijevog
  klika postupno ga lomi. Zdravlje bloka i promjene svijeta sprema server, a
  slomljeni registrirani blok dodaje se u inventar ako ima mjesta. Novi igrači
  dobivaju 20 blokova zemlje.
- Odabrani item vidi se u ruci drugih igrača, a pogođeni igrač nakratko pocrveni.
  Udaljenost prikaza iz postavki vrijedi i za igrače i ovce. Operator može
  koristiti `/summon sheep` ili `/summon sheep 1 2 3` te teleportirati aktivnog
  igrača naredbom `/tp <ime> 1,2,3`.
  Odaberi ih brojkama ili kotačićem i upotrijebi desnim klikom. Tab otvara
  inventar od 30 slotova i sedam mjesta za opremu (kaciga, oklop, noge,
  čizme, ogrlica i dva prstena). Klikni item pa odredište ili ga povuci;
  zauzeti slotovi se zamjenjuju. Server dopušta samo odgovarajuću registriranu
  opremu, jedan item po mjestu, i čuva sadržaj. Obični stack ima najviše 9999
  itema, a alati s trajnošću i oprema po jedan. Operator može dodati item naredbom
  `/give base:clock 2` sebi ili `/give <ime igrača> <item-id> [broj]` drugome.
- Nakon prijave server šalje spremljenu poziciju i pogled; novi igrač započinje
  na `(0, 1, 0)`. Klijent provjerava promjene svakih 0,1 sekundu i šalje novi
  transform kada se pozicija, pitch ili yaw promijene. Server provjerava duljinu
  i vrijednosti paketa, ograničenja brzine i visine skoka te putanju prema
  blokovima u spremljenom ili generiranom svijetu. Nevaljano kretanje ispravlja
  na posljednju prihvaćenu poziciju; klijent potvrđuje ispravak prije nastavka.
  Klijent i dalje lokalno predviđa kretanje radi odzivnosti.
- Klijent učitava chunkove oko trenutačne pozicije i uklanja udaljene chunkove.
  Fizika i kretanje čekaju dok se chunk u kojem je igrač ne učita, uključujući
  potvrdu praznih chunkova.
  Vidljivost drugih igrača prati isti raspon: jedan chunk u svakom smjeru, po
  sve tri osi. Server šalje stanje i promjene vidljivih igrača te uklanjanje
  kada napuste raspon ili umru. Nakon odjave živi igrač ostaje na spremljenoj
  poziciji kao uspravan uspavani lik. Pogledaj ga iz najviše pet blokova i
  pritisni F za pregled njegova inventara; pregled je samo za čitanje, a server
  provjerava pogled i prepreke. Povratkom igrača uspavani lik nestaje.
  Pozicije aktivnih igrača se na klijentu interpoliraju;
  modeli imaju tijelo, glavu, udove i jednostavnu animaciju kretanja.
- Svaki igrač započinje s 20 healtha. Udarci i liječenje imaju doseg do 5 blokova
  i razmak od 0,5 sekundi između radnji. Server provjerava da pogled
  pogađa cilj i da ga ne zaklanja blok. Pad nanosi jedan bod štete za svaki
  cijeli blok iznad 3 bloka. Kod 0 healtha prikazuje se zaslon smrti s gumbom
  **Respawn**; igrač se vraća na `(0, 1, 0)` s punim healthom. Health se sprema
  u save; pri ponovnoj prijavi mrtvi igrač automatski oživljava na početnoj
  poziciji. Postojeće baze dobivaju stupac za health sa zadanom vrijednošću 20.
- Klijent i server učitavaju DLL datoteke iz `Mods` direktorija pri pokretanju.
  Base mod, instalacija i teksture opisani su u [Base uputama](BaseMod/README.md).
  Potpuni API za modove još nije implementiran.

Ograničenja: istodobne prijave s istim korisničkim imenom odbijaju se, ali imena
nisu zaštićena lozinkom. Operator je vezan uz ime, a ne autentificirani račun,
pa drugi korisnik može preuzeti ovlasti prijavom pod tim imenom kada je slobodno.
Koristi operatore samo na pouzdanoj mreži. Mods gumb, izrada itema,
te uređivanje tuđeg inventara još nisu implementirani. Server ne simulira gravitaciju autoritativno:
klijent i dalje šalje pozicije, pa provjere ne sprečavaju sve oblike varanja,
poput zadržavanja u zraku. Mrežna tolerancija ne može jamčiti odsutnost korekcija
na svim vezama.

## Statovi

`ModForge.Core.StatCollection` je zajednički spremnik imenovanih, tipiziranih
statova. `Add<T>(name, value)` dodaje stat, a `Get<T>(name).Value` ga čita ili
mijenja. `StatChanged` se aktivira kada se vrijednost zaista promijeni; pogrešan
naziv ili tip prijavljuje grešku. Svaki klijentski `GameObject` ima kolekciju
`Stats`, a server koristi istu kolekciju za stanje povezanog igrača.

Igrač ima `Health` i `MaxHealth` kao `int` statove. Server upravlja štetom i
šalje zdravlje vlasniku, a HUD prikazuje primljene vrijednosti. Isti se mehanizam
može koristiti za druge objekte. Trajnost alata čuva se zasebno u inventaru;
server troši alat pri rudarenju, a klijent prikazuje preostalu trajnost.

## Vremenski Modovi

Serverski mod definira vrstu vremena kao klasu izvedenu iz `WeatherType`, s
javnim konstruktorom bez parametara i jedinstvenim ID-jem:

```csharp
using ModForge.Server;

public sealed class Storm : WeatherType
{
  public override string Id => "example:storm";
}
```

Klijentski mod definira vizualni efekt s istim ID-jem. Učitavač ga pronalazi
refleksijom, bez ručne registracije:

```csharp
using ModForge.Client.Rendering;
using ModForge.Client;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

[WeatherEffect("example:storm")]
public sealed class StormEffect : IWeatherEffect
{
  private readonly RainWeatherEffect rain;
  public StormEffect(GraphicsDevice device) => rain = new RainWeatherEffect(device);
  public void Update(GameTime time, Camera camera) => rain.Update(time, camera);
  public void Draw(Camera camera) => rain.Draw(camera);
  public void Dispose() => rain.Dispose();
}
```

Za vlastiti efekt implementiraj `IWeatherEffect` (`Update`, `Draw`, `Dispose`).
Klijentski i serverski DLL treba staviti u odgovarajuće `Mods` direktorije.
Izbornik Mods uključuje i isključuje modove po poddirektoriju (DLL datoteke
izravno u `Mods` zasebni su modovi). Stanje isključenih modova sprema se u
`Mods/.modforge-disabled.json`; klijent i server koriste isto stanje samo kada
učitavaju isti direktorij. Ugrađeni i radni `Mods` direktoriji mogu biti različiti.
Promjene vrijede za buduće igre i pokretanja servera. Već pokrenutu igru ili
server treba ponovno pokrenuti: učitani assemblyji ne uklanjaju se iz procesa.
Server sprema ID i šalje ga klijentima; klijent bez odgovarajućeg efekta ga ne
prikazuje, a server ne otvara spremljeni svijet kojem nedostaje vremenski mod.
Upute za dodavanje itema nalaze se u [Base uputama](BaseMod/README.md).

## Mrežni protokol

TCP poruke imaju zaglavlje od 1 bajta za kod i 2 bajta za duljinu podataka
(`ushort`), nakon čega slijedi sadržaj. Maksimalna duljina sadržaja je 65535
bajtova. Na uobičajenim little-endian platformama duljine i numerička polja
zapisuju se little-endian; oba kraja trenutačno moraju koristiti isti format.

| Smjer | Kod | Sadržaj |
| --- | --- | --- |
| Klijent → server | 0 | Korisničko ime kao UTF-8 bajtovi |
| Klijent → server | 1 | `ChunkRequestData`: tri `int32` apsolutne koordinate chunka |
| Klijent → server | 2 | `PlayerTransformData`: pet 32-bitnih floatova: X, Y, Z, pitch, yaw |
| Klijent → server | 3 | `PlayerIdData`: ID napadnutog igrača |
| Klijent → server | 4 | Prazan paket: igrač je sletio |
| Klijent → server | 5 | Prazan paket: zahtjev za respawn |
| Klijent → server | 6 | `PlayerIdData`: potvrda ID-a korekcije kretanja |
| Klijent → server | 8 | Chat poruka ili naredba kao UTF-8 bajtovi, najviše 512 bajtova |
| Klijent → server | 10 | Zamjena dvaju slotova vlastitog inventara |
| Klijent → server | 11 | ID uspavanog igrača za pregled inventara |
| Klijent → server | 14 | Borbena radnja, odabrani slot i ID cilja |
| Server → klijent | 0 | Tekstualna poruka kao UTF-8 bajtovi |
| Server → klijent | 1 | `ChunkData`: vrste blokova, koordinate, veličina i blokovi |
| Server → klijent | 2 | `PlayerStateData`: ID veze, korisničko ime i transformacija vidljivog igrača |
| Server → klijent | 3 | `PlayerIdData`: ukloni igrača iz prikaza |
| Server → klijent | 4 | `PlayerHealthData`: trenutačni i maksimalni health vlasnika |
| Server → klijent | 5 | `PlayerTransformData`: početna pozicija ili pozicija nakon respawna |
| Server → klijent | 6 | `MovementCorrectionData`: ID korekcije i prihvaćena transformacija |
| Server → klijent | 7 | `WorldTimeData`: normalizirano vrijeme i trajanje dana u sekundama |
| Server → klijent | 9 | `WeatherData`: ID trenutačne vrste vremena |
| Server → klijent | 10 | `InventoryState`: vlasnik, način pristupa i sadržaj slotova |
| Server → klijent | 12 | `SleepingPlayerData`: ID, ime i položaj uspavanog igrača |
| Server → klijent | 13 | `SleepingPlayerIdData`: uklanjanje uspavanog igrača iz prikaza |
| Server → klijent | 14 | `ArrowShotData`: potvrđeni hitac za prikaz strijele |

Inventarski protokol koristi isti zapis i operaciju zamjene: slotovi 0–29 su
spremište, a 30–36 oprema. Stariji klijenti ne mogu čitati stanje s opremom;
klijent i server trebaju odgovarajuću verziju. Server modovi registriraju
opremu implementacijom `ModEquipmentItem` s ID-om i `EquipmentKind`. Base mod
zasad ne dodaje predmete opreme niti statistike za njih.

Pitch i yaw izraženi su u radijanima. Zahtjevi za chunkove obrađuju se relativno
prema serverovoj poziciji igrača i trenutačni je raspon jedan chunk u svakom
smjeru. Numerička polja `NetworkData` pišu se redoslijedom deklaracije; stringovi
imaju `int32` duljinu u bajtovima i UTF-8 sadržaj, a polja imaju `int32` broj
elemenata. Protokol nije kompatibilan sa starim klijentom/serverom koji je
koristio bajtne koordinate chunkova ili nije podržavao početno stanje i korekcije:
oba programa treba nadograditi zajedno.

## Provjera

```bash
dotnet build ModForge.Server/ModForge.Server.csproj
dotnet build ModForge.Client/ModForge.Client.csproj
python -m unittest discover -s tests -v
```

Testovi pokreću buildani Debug server u privremenom direktoriju, povezuju TCP
klijente i provjeravaju migraciju, spremanje healtha, vidljivost, napade,
sudare, kretanje, pad, respawn i odspajanje. Server izravno koristi noviju verziju izvorne SQLite biblioteke kako
bi izbjegao ranjivu verziju koju EF Core inače povlači tranzitivno.
