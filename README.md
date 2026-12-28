# Hogwarts Legacy mod hibajavító (ArcaneMP)

Windows-program az ArcaneMP szerverekhez való csatlakozáskor jelentkező modtelepítési hibákra, például:

```text
ApplyModConfig returned Error_ModStageFailed (3) staging required mod(s)
```

**Letöltés:** [HogwartsLegacy-ModHibajavito.exe](https://github.com/GraceLutz/ArcaneMPModsfixer/raw/main/HogwartsLegacy-ModHibajavito.exe). Telepíteni nem kell. Windows 10 vagy 11 szükséges hozzá.

> Az exe nincs aláírva, ezért a Windows figyelmeztethet: „További információ”, majd „Futtatás mindenképpen”.

## Használat

1. Zárd be a játékot és az ArcaneMP-t, majd indítsd el a programot.
2. A program megkeresi a játékot (Steam, Epic, Xbox, bármelyik meghajtón) és az ArcaneMP-t. Ha valamelyiket nem találja, add meg a mappáját a **Tallózás** gombbal.
3. Nyomd meg az **Automatikus javítás** gombot. A program előbb kiírja, mit fog csinálni, és rákérdez.
4. Indítsd el az ArcaneMP-t, és csatlakozz a szerverre.

Ha ezután is hibát kapsz, nyomd meg újra a gombot: ilyenkor a program a teljes javítást ajánlja fel.

## Mit csinál?

### Automatikus javítás

Az `Error_ModStageFailed` hibánál a modok letöltődnek, de nem kerülnek be a játékba. A program kiolvassa az `ArcaneMP.log` fájlból a hiányzó modokat, és bemásolja őket innen:

```text
Dokumentumok\Hogwarts Legacy\Mods\87986\<modazonosító>_<fájlazonosító>
```

ide:

```text
...\Hogwarts Legacy\Phoenix\Mods\<mod neve>
```

Közben létrehozza a `Mods` mappát, ha nincs, és leveszi az írásvédettséget. Nem töröl semmit, és nem kell újra letölteni a modokat. Akkor is működik, ha a játék nem a C: meghajtón van; a C:-n rossz helyen maradt `Phoenix\Mods` tartalmát átteszi a játék mellé.

### Teljes javítás (5 lépés)

1. Eltávolítja a `Hogwarts Legacy` mappát az AppData\Local mappából.
2. Létrehozza a `Phoenix\Mods` mappát.
3. Eltávolítja a `Hogwarts Legacy` mappát a Dokumentumok mappából. Ebben vannak a letöltött modok is, ezért az ArcaneMP újra letölti őket.
4. Leveszi az írásvédettséget a játék mappájáról.
5. Elindítja az alapjátékot. Várd meg a shaderek betöltését, majd lépj ki belőle.

### Modok ki- és visszakapcsolása

Akkor kell, ha az alapjáték egy karakter betöltésekor ezt írja:

```text
Your mods were unable to be deactivated. Please manually delete your mods in the Hogwarts Legacy game folder before trying to load the character.
```

1. Lépj ki a játékból, és nyomd meg a **Modok kikapcsolása** gombot. A program a `Phoenix\Mods` tartalmát a mellette lévő `Phoenix\ModFixer-DisabledMods` mappába teszi. Semmit nem töröl.
2. Indítsd el az alapjátékot, és töltsd be a karaktert.
3. Mielőtt újra csatlakozol az ArcaneMP szerverre, nyomd meg a **Modok visszakapcsolása** gombot.

### Modhiba kiolvasása

Kiírja a hibakódot és a hiányzó modokat. Semmit nem módosít. A **Jelentés másolása** gombbal beküldheted.

## Játékállások

A sztori mentései az AppData mappában vannak (`Saved\SaveGames`). A teljes javítás ezért nem törli a mappákat, hanem ide helyezi át őket:

```text
C:\Users\NÉV\HogwartsLegacy_Mentes
```

A **Játékállások visszaállítása** gomb innen teszi vissza a mentéseket. Ha minden működik, a mappát kézzel törölheted.

## Állapot

A programot szimulált Windows-környezetben (Wine) teszteltük, valódi játékkal és ArcaneMP klienssel még nem.

## Fordítás forráskódból

.NET SDK 8 szükséges hozzá:

```bash
dotnet build -c Release -o kesz
```

Ez nem hivatalos program, nem az ArcaneMP vagy a Warner Bros. Games készítette.
