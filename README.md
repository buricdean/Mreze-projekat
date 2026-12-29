# Kolaborativni servis za praćenje zadataka

Projekat iz računarskih mreža (projekat 61). Rješenje sadrži četiri projekta:

- **Server**: čuva zadatke i opslužuje sve klijente pomoću funkcije `Select`
- **Menadzer**: dodaje zadatke, prati ih i mijenja rokove
- **Zaposleni**: preuzima i završava zadatke
- **Zajednicko**: klasa `ZadatakProjekta` koju koriste sve aplikacije

Skica implementacije je u folderu `Skica`.

## Pokretanje

1. Otvoriti `MrezeProjekat.sln` u Visual Studio-u i uraditi Build Solution.
2. Pokrenuti `Server`, pa zatim `Menadzer` i `Zaposleni`.
3. Za više klijenata na istom računaru, svakom zadati broj kao argument, npr. `Menadzer.exe 1` i `Menadzer.exe 2`. Tako svaki ima svoj fajl sa korisničkim imenom.

Za rad na dva računara, u klijentima promijeniti `SERVER_IP` na IP adresu servera.

## Poruke

| Protokol | Ko šalje | Poruka |
|---|---|---|
| UDP | menadžer | `MENADZER:[korisnicko ime]` |
| UDP | menadžer | `ZADACI:[korisnicko ime]` |
| UDP | zaposleni | `ZAPOSLENI:[korisnicko ime]` |
| TCP | menadžer | `DODAJ`, pa objekat `ZadatakProjekta` |
| TCP | menadžer | `[nazivZadatka]:[novi rok]` |
| TCP | zaposleni | `LISTA` |
| TCP | zaposleni | `[naziv zadatka]` |
| TCP | zaposleni | `[naziv zadatka]:Završen` ili `[naziv zadatka]:Završen:[komentar]` |
