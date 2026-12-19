# Testovi

Ovaj direktorij sadrži Python integracijske testove i male .NET probe za
klijentski/server-side mod loading. Python testovi pokreću buildove i testne
servere u privremenim direktorijima.

Pokreni cijeli skup iz korijena repozitorija:

```bash
python -m unittest discover -s tests -v
```

`BaseModProbe/` provjerava otkrivanje Base tipova, a `PlayerVisualProbe/`
provjerava serverovu vizualnu/sinkronizacijsku logiku. Pomoćne `.cs` datoteke
koje Python testovi kompajliraju nalaze se izravno u ovom direktoriju.
