# Hogwarts Legacy mod hibajavító (ArcaneMP)

Windows-program az ArcaneMP szerverekhez való csatlakozáskor jelentkező modtelepítési hibákra, például:

```text
ApplyModConfig returned Error_ModStageFailed (3) staging required mod(s)
```

**Letöltés:** [HogwartsLegacy-ModHibajavito.exe](https://github.com/GraceLutz/ArcaneMPModsfixer/raw/main/HogwartsLegacy-ModHibajavito.exe). Telepíteni nem kell. Windows 10 vagy 11 szükséges hozzá.

> Az exe nincs aláírva, ezért a Windows figyelmeztethet: „További információ”, majd „Futtatás mindenképpen”.

## Használat

1. Zárd be a játékot és az ArcaneMP-t, majd indítsd el a programot.
2. Ha nem találja meg a játékot vagy az ArcaneMP-t, add meg a mappájukat a **Tallózás** gombbal.
3. Nyomd meg a **Javítás indítása** gombot. A program előbb kiírja, mit fog csinálni, és rákérdez.
4. Amikor elindul az alapjáték, várd meg a shaderek betöltését, majd lépj ki belőle.
5. Indítsd el az ArcaneMP-t, és csatlakozz a szerverre.

## Mit csinál?

- **Modhiba kiolvasása:** az `ArcaneMP.log` fájlból kiírja a hibakódot, a hibás sorokat és a modazonosítókat, és felsorolja a telepített modokat. Ez semmit nem módosít.
- **1. és 3. lépés:** eltávolítja a `Hogwarts Legacy` mappát az AppData\Local és a Dokumentumok mappából.
- **2. lépés:** létrehozza a `Phoenix\Mods` mappát a játék mellett, bármelyik meghajtón van. A rossz helyen (például a C: meghajtón) maradt `Phoenix\Mods` tartalmát átteszi ide.
- **4. lépés:** leveszi az írásvédettséget a játék mappájáról.
- **5. lépés:** elindítja az alapjátékot, és megvárja, amíg kilépsz belőle.

## Játékállások

A sztori mentései az AppData mappában vannak (`Saved\SaveGames`). A program ezért nem törli a mappákat, hanem ide helyezi át őket:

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
