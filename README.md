# Hogwarts Legacy mod hibajavító (ArcaneMP)

Windows-program az ArcaneMP szerverekhez való csatlakozáskor jelentkező modtelepítési hibákra, például:

```text
ApplyModConfig returned Error_ModStageFailed (3) staging required mod(s)
Couldn't install required mod(s): ...
Couldn't copy ... into ...\Phoenix\Mods\...: ... is open in ArcaneMP Launcher.
Not enough disk space for ...: needs 305 MB, 237 MB free in ...
CF Error 3 (FailedToInitialize): Not initialized
The local mod library (GetInstalledMods) didn't load in 60 s
CF Error 1 (ApiError) [server unreachable]: Failed (serverUnreachable)
ArcaneMP can't run on this copy of Hogwarts Legacy: 1 game function it needs wasn't found in it.
CF Error 2 (FileSystemError): free-space check failed
Failed to load JSON launcher config
```

**Letöltés:** [HogwartsLegacy-ModHibajavito.exe](https://github.com/GraceLutz/ArcaneMPModsfixer/raw/main/HogwartsLegacy-ModHibajavito.exe). Telepíteni nem kell. Windows 10 vagy 11 szükséges hozzá.

> Az exe nincs aláírva, ezért a Windows figyelmeztethet: „További információ”, majd „Futtatás mindenképpen”.

## Használat

1. Indítsd el a programot. Magától megkeresi a játékot (Steam, Epic, Xbox, bármelyik meghajtón) és az ArcaneMP-t. Ha valamelyiket nem találja, add meg a mappáját a **Tallózás** gombbal.
2. Nyomd meg az **Automatikus javítás** gombot.
3. Válaszd ki, hol jött a hiba:
   - **Az ArcaneMP szerveren:** a program kijavítja a modokat, és elindítja az ArcaneMP-t.
   - **Az alapjátékban (sztori):** félreteszi a modokat, elindítja a játékot, és kilépés után visszateszi őket. Addig hagyd nyitva a programot.
   - **El sem indul az ArcaneMP:** ellenőrizteti a játék fájljait, majd elindítja az ArcaneMP-t.

Ha a szerveren ezután is hibát kapsz, nyomd meg újra a gombot: ilyenkor a program a teljes javítást ajánlja fel.

## Frissítés

A program az 1.8-as változattól magától frissül: induláskor megnézi a GitHubon, van-e újabb, letölti, és újraindul. Internet nélkül is működik, ilyenkor a meglévő változat fut. Az 1.7-es vagy régebbi változatot még egyszer kézzel kell letölteni.

## Mit csinál?

### Automatikus javítás: szerver

Az `Error_ModStageFailed` hibánál a modok letöltődnek, de nem kerülnek be a játékba. A program kiolvassa az `ArcaneMP.log` fájlból a hiányzó modokat, és bemásolja őket innen:

```text
Dokumentumok\Hogwarts Legacy\Mods\87986\<modazonosító>_<fájlazonosító>
```

ide:

```text
...\Hogwarts Legacy\Phoenix\Mods\<mod neve>
```

Közben létrehozza a `Mods` mappát, ha nincs, és leveszi az írásvédettséget. Nem kell újra letölteni a modokat. Akkor is működik, ha a játék nem a C: meghajtón van; a C:-n rossz helyen maradt `Phoenix\Mods` tartalmát átteszi a játék mellé.

Ha a játék vagy az ArcaneMP még fut (akár a háttérben ragadva), a program rákérdez, majd bezárja, mert nyitva tartja a modok fájljait. A félbemaradt modmappákat teljes példányra cseréli.

Hogy legyen hely, törli a modok régi, fölösleges példányait: a régebbi letöltéseket és a korábbi javítások mentésében maradt modokat. Csak azt törli, amiből megvan ugyanaz vagy egy újabb példány. A játékállásokhoz nem nyúl. Ha így sincs elég hely, kiírja, melyik meghajtón mennyi hiányzik.

A `FailedToInitialize` hibát többnyire a Windows zsarolóprogram-védelme okozza, mert nem engedi, hogy az ArcaneMP a Dokumentumok mappába írjon. Ha be van kapcsolva, a program rákérdez, és rendszergazdai engedéllyel felveszi az engedélyezettek közé az ArcaneMP-t, a játékot és saját magát. A védelem bekapcsolva marad. Ha a Dokumentumok a OneDrive-ban van, és a OneDrive nem fut, elindítja.

Az engedélyt itt vonhatod vissza: Windows biztonság > Vírus- és veszélyforrások elleni védelem > Zsarolóprogramok elleni védelem kezelése.

A `FileSystemError` („free-space check failed”) hibánál az ArcaneMP nem fér hozzá a letöltések mappájához (`Dokumentumok\Hogwarts Legacy\Mods\87986`). Ez jogosultsági hiba, nem helyhiány. A program kipróbálja az írást, létrehozza a mappát, ha hiányzik, és ha kell, rendszergazdai engedéllyel írási jogot ad rá a felhasználódnak.

A `serverUnreachable` hibánál a CurseForge nem válaszolt letöltés közben. A program megnézi, eléri-e a gép a CurseForge-ot. Ha igen, újraindítja az ArcaneMP-t, ha nem, kiírja, mit érdemes ellenőrizni. Az eddig letöltött modok megmaradnak, ezért ilyenkor teljes javítást sem ajánl.

### Teljes javítás (5 lépés)

Az első lépés előtt minden modot töröl, ugyanúgy, mint a **Minden mod törlése** gomb. A szerverhez szükségeseket az ArcaneMP újra letölti.

1. Eltávolítja a `Hogwarts Legacy` mappát az AppData\Local mappából.
2. Létrehozza a `Phoenix\Mods` mappát.
3. Eltávolítja a `Hogwarts Legacy` mappát a Dokumentumok mappából.
4. Leveszi az írásvédettséget a játék mappájáról.
5. Elindítja az alapjátékot. Várd meg a shaderek betöltését, majd lépj ki belőle. Ezután a program visszateszi a játékállásaidat, és elindítja az ArcaneMP-t.

### Automatikus javítás: el sem indul az ArcaneMP

**„Failed to load JSON launcher config”:** üres vagy sérült az ArcaneMP saját beállításfájlja, az `ArcaneMPLauncher.exe` melletti `ArcaneMP_launcher.json`. Ezt minden automatikus javítás megnézi, mielőtt elindítja az ArcaneMP-t: a sérült fájlt átnevezi (`.hibas-…`), az ArcaneMP pedig újat készít. Kézzel: töröld ezt a fájlt, és indítsd el az ArcaneMP-t.

Ugyanez az üzenet jön akkor is, ha az ArcaneMP útvonalában **ő** vagy **ű** betű van (például a Windows-felhasználónévben), mert az indító ezt nem tudja kezelni. Ilyenkor a program rákérdez, átteszi az ArcaneMP-t a `C:\ArcaneMP` mappába, és ikont tesz az asztalra.

**„ArcaneMP can't run on this copy of Hogwarts Legacy”:** ez nem modhiba: az ArcaneMP nem ismerte fel a játék `HogwartsLegacy.exe` fájlját, mert egy másik program belenyúl a futó játékba, mert az ArcaneMP vagy a játék elavult, vagy mert valami kicserélte a fájlt.

A program először megnézi, vannak-e más programok fájljai a játék exe-je mellett, például `version.dll` (akadásjavító), `dwmapi.dll` (UE4SS) vagy `dxgi.dll` (ReShade). Ha igen, rákérdez, átteszi őket a `Phoenix\ModFixer-SetAside` mappába, és elindítja az ArcaneMP-t. Semmit nem töröl; visszatenni a `Phoenix\Binaries\Win64` mappába kell őket.

Ha nincs ilyen fájl, ellenőrizteti a játék fájljait. Steames játéknál elindítja az ellenőrzést. Epicnél megnyitja a könyvtárat, és megmutatja, hová kell kattintani: **... > Kezelés > Ellenőrzés**. Utána elindítja az ArcaneMP-t, amely frissíti magát. A játékállások és a modok megmaradnak. Ha egyszerre sok játékosnál jelenik meg ez a hiba, a fájlellenőrzés nem segít: meg kell várni az ArcaneMP frissítését.

### Minden mod törlése

Ezt a gombot a **További lehetőségek** alatt találod. Akkor használd, ha a gépen maradtak olyan régi modok, amelyek már nem kellenek a szerverhez: az ArcaneMP ezeket csak kikapcsolja. A program kiírja, mit töröl, és előtte rákérdez. Ezeket a mappákat üríti ki:

```text
Dokumentumok\Hogwarts Legacy\Mods\87986
...\Hogwarts Legacy\Phoenix\Mods
```

A kikapcsolt, a kézzel bemásolt és a program mentéseiben maradt modokat is törli. Ezt nem lehet visszavonni. A játékállások megmaradnak. Az ArcaneMP saját `Phoenix\ArcaneMP-ParkedMods` mappájához nem nyúl.

### Automatikus javítás: alapjáték

Erre a hibára való, amit az alapjáték egy karakter betöltésekor ír ki:

```text
Your mods were unable to be deactivated. Please manually delete your mods in the Hogwarts Legacy game folder before trying to load the character.
```

A program a `Phoenix\Mods` tartalmát a mellette lévő `Phoenix\ModFixer-DisabledMods` mappába teszi, elindítja a játékot, és kilépés után mindent visszatesz. Semmit nem töröl. Kézzel is megteheted a **További lehetőségek** alatt a **Modok kikapcsolása** gombbal.

### Modhiba kiolvasása

Kiírja a hibakódot és a hiányzó modokat. Semmit nem módosít. A **Jelentés másolása** gombbal beküldheted.

## Játékállások

A sztori mentései az AppData mappában vannak (`Saved\SaveGames`). A teljes javítás ezért nem törli a mappákat, hanem ide helyezi át őket:

```text
C:\Users\NÉV\HogwartsLegacy_Mentes
```

A program a végén innen magától visszateszi a játékállásokat. Ha közben megszakadt, a **További lehetőségek** alatt a **Játékállások visszaállítása** gombbal pótolhatod. Ha minden működik, a mappát kézzel törölheted.

## Állapot

A programot szimulált Windows-környezetben (Wine) teszteltük, valódi játékkal és ArcaneMP klienssel még nem.

## Fordítás forráskódból

.NET SDK 8 szükséges hozzá:

```bash
dotnet build -c Release -o kesz
```

Ez nem hivatalos program, nem az ArcaneMP vagy a Warner Bros. Games készítette.
