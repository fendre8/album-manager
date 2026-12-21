# Albumkezelő – felhasználói útmutató

*[English version](en.md)*

Az Albumkezelő egy vegyes fotómappából (telefon, fényképezőgép, csevegőalkalmazások,
letöltések, képernyőképek) olyan fájlokat készít, amelyeket a fotólabor változtatás nélkül
ki tud nyomtatni:

- minden kép a nyomat arányára van vágva (10×15 cm-hez 3:2), úgy, hogy **senkinek ne vágja
  le a fejét**;
- a fájlok a fénykép készítésének idejéről kapják a nevüket (`20240712_183015.jpg`), így
  sorrendben jelennek meg;
- a fotóidat az alkalmazás **soha nem módosítja**: minden változtatás egy projektfájlba
  kerül, és csak az exportáláskor érvényesül.

Az útmutató a teljes folyamatot végigveszi: [telepítés](#1-telepítés),
[projekt létrehozása](#2-projekt-létrehozása), [a kivágások ellenőrzése](#3-a-képek-átnézése),
[nevek és dátumok javítása](#4-nevek-és-dátumok) és [exportálás a laborba](#5-exportálás-a-laborba).

> A képernyőképeken közkincs NASA-fotók (az Apollo–11 legénysége) és tesztképek láthatók,
> nem személyes fotók.

## 1. Telepítés

Az Albumkezelőhöz Windows 11 kell. A [GitHub Releases oldalról](https://github.com/fendre8/album-manager/releases)
töltheted le; a lépések részletesen az [INSTALL.md](../INSTALL.md)-ben vannak (angolul):

1. Egyszer bízz meg a projekt tanúsítványában (`AlbumManager.cer`). Ehhez rendszergazdai
   jog kell.
2. Nyisd meg az `AlbumManager_x64.appinstaller` fájlt (Arm-os gépen az
   `AlbumManager_arm64.appinstaller`-t), és válaszd a **Telepítés** gombot.

Így telepítve az alkalmazás magától keresi és felajánlja az új verziókat.

Az alkalmazás magyarul és angolul érhető el, és a Windows megjelenítési nyelvét követi. Más
nyelvhez nyisd meg a **Beállítások**at (fogaskerék bal alul), válaszd ki a nyelvet, majd az
**Újraindítás most** gombot.

## 2. Projekt létrehozása

![A kezdőlap](images/hu/01-home.png)

Egy projekt egy fotómappához tartozik. A **Kezdőlap**on:

- **Új projekt mappából…**: kiválasztod a fotókat tartalmazó mappát. Csak a közvetlenül
  benne lévő fájlok kerülnek a projektbe, az almappáiban lévők nem.
- **Projekt megnyitása…**: egy meglévő projektfájl (`.albumproj`) megnyitása.
- **Legutóbbi projektek**: a nemrég megnyitott projektek; a × eltávolítja a listából (maga a
  projekt megmarad).

A projektfájl a fotómappán belül egy `_album-manager` mappába kerül. Ezen kívül semmit nem
ír a fotóid mellé.

> **Tipp:** ha a fotók máshol is megvannak (például a telefonról szinkronizálódnak), egy
> másolaton dolgozz. Az Albumkezelő többször is beolvassa a képeket, és ha közben egy
> szinkronizálás módosítja őket, módosult képként jelennek meg.

![Fut az elemzés egy új projektben](images/hu/02-analysing.png)

A mappa beolvasása után a háttérben elindul az **elemzés**: megkeresi az arcokat, és
összehasonlítja a képeket, hogy kiszűrje a duplikátumokat. Közben nyugodtan dolgozhatsz; a
**Megszakítás** leállítja, az **Elemzés** később folytatja. A még nem elemzett képeken
*Elemzés…* látható, és addig középre igazított kivágást kapnak.

A nem képfájlok és a sérült fájlok a **Nem olvasható fájlok** alatt látszanak; ezek
egyszerűen kimaradnak.

Amikor újra megnyitsz egy projektet, a mappát ismét beolvassa: az új fotókat hozzáadja, a
módosultakat újra elemzi, az eltűnteket eltávolítottként jelöli. A felül megjelenő üzenet
megmondja, mi változott.

## 3. A képek átnézése

![A képrács](images/hu/03-review.jpg)

A **Projekt** oldalon minden kép a tervezett kivágásával látszik: a világos keret az, ami a
nyomatra kerül, a sötétített rész levágódik. A képek alatti címkék jelzik, mit érdemes
megnézni:

| Címke | Jelentése |
|---|---|
| **Nincs arc** | Nem talált arcot, ezért középre vág. Nézd meg, ha emberek vannak a képen. |
| **Arcok nem férnek be** | Az arcok nem férnek bele mind a nyomat arányába, valamelyik levágódik. |
| **Arc a szélén** | Egy arc közel van a kivágás széléhez. |
| **Tájolás** | A kép valószínűleg el van fordulva. |
| **Kis felbontás** | A kivágásban kevesebb a pixel, mint ami éles nyomathoz kell az exportprofil nyomatméretén és DPI-jén (10×15 cm-hez 300 DPI-n 1772×1181). Kinyomtatható, de elmosódott lehet. |
| **Duplikátum?** | Egy másik képre hasonlít (például ugyanaz a fotó csevegőn keresztül elküldve). Rákattintva [összevetheted a másolatokat](#duplikátumok-összevetése). Ha már eldöntötted, melyik marad, **Duplikátum (eldöntve)** a címke. |
| **Nincs dátum** | Nem talált készítési dátumot; lásd [nevek és dátumok](#4-nevek-és-dátumok). |
| **Kitöltve** | A teljes kép megmarad, sávokkal kiegészítve (alapból a képernyőképek). |
| **Kézi** | Kézzel módosítottad. |
| **Kihagyva** | Nem kerül az exportba. |

A rács feletti listákkal szűkítheted a képeket:

- **Megjelenítés**: címke szerinti szűrés. Az **Átnézendő** minden figyelmeztetéssel
  rendelkező képet mutat; nagy mappánál így a leggyorsabb végigmenni.
- **Forrás**: csak a fényképezőgépes, a képernyőképek, a letöltött vagy az ismeretlen
  eredetű képek.
- **Arcok**: a felismert arcok bekeretezése a képeken.
- **Kihagyás / visszavétel** (vagy az **X** billentyű): a kijelölt képek kihagyása az
  exportból, vagy visszavétele. Semmi nem törlődik.

### Több kép módosítása egyszerre

Több képet a **Ctrl+kattintással** és a **Shift+kattintással** jelölhetsz ki, a **Ctrl+A**
pedig az összes látható képet kijelöli. A kijelölt képek száma a szűrők mellett látszik. A
**Kijelölés** gomb (vagy jobb kattintás a rácson) műveletei mindegyikükre hatnak:

| Művelet | Billentyű | Mit csinál |
|---|---|---|
| **Kihagyás / visszavétel** | X | Kihagyja a képeket az exportból, vagy visszaveszi őket. |
| **Illesztés: vágás** / **Illesztés: kitöltés** | C / P | Levágja őket, vagy minden képet egészben megtart, a profil színével kitöltve. |
| **Vissza automatikusra** | Ctrl+0 | Elveti a kézi kivágást és illesztést; a forgatás megmarad. |
| **Forgatás balra / jobbra** | Ctrl+L / Ctrl+R | Minden képet 90°-kal elforgat. |
| **Dátum megadása…** | D | Minden képnek ugyanazt a dátumot adja (egy napot, és ha kell, időpontot). |
| **Dátumok eltolása…** | Shift+D | Minden kép dátumához ugyanannyit ad hozzá, például +1:00-t egy órát késő gépnél. A dátum nélküli képek nem változnak. |
| **Megnyitás az elnevezés nézetben** | N | Megmutatja a kijelölt képek nevét és dátumát. |
| **Duplikátumok összevetése…** | U | Megnyitja a kijelölt kép duplikátumcsoportjának [összevetését](#duplikátumok-összevetése). |

A billentyűk akkor működnek, ha a rácson van a fókusz. A szűrők és a kijelölés együtt is
használhatók: például válaszd a **Megjelenítés: Nincs arc** szűrőt, nyomd meg a **Ctrl+A**-t,
majd a **P**-t, és mindegyik kép kitöltést kap. Minden művelet egyetlen lépés a **Ctrl+Z**
számára, akárhány képet módosított.

### Duplikátumok összevetése

Ugyanaz a kép gyakran kétszer is megvan: az eredeti fényképezőgépes fotó és egy csevegőn
elküldött, kisebb másolat. Kattints egy **Duplikátum?** címkére (vagy nyomd meg az **U**-t a
képen), és a csoport másolatai egymás mellett jelennek meg. A rács feletti **Duplikátumok
átnézése** gombbal sorban végigmehetsz az összes még eldöntendő csoporton.

Minden másolat alatt látszik a képmérete, a fájlmérete, a formátuma, a forrása, a felvétel
ideje, és hogy van-e benne EXIF adat. A program színes kerettel javasolja, melyik maradjon: a
legtöbb pixelből álló; ha ez egyforma, az, amelyiknek a fájljában benne van a felvétel ideje;
végül a fényképezőgépes fotó a letöltött vagy csevegős másolattal szemben.

| Művelet | Billentyű | Mit csinál |
|---|---|---|
| **A javaslat marad** | K | A javasolt másolat marad, a többi kimarad az exportból. |
| **Ez maradjon** | 1–9 | Az a másolat marad (balról számozva), a többi kimarad. |
| **Nem duplikátumok** | N | Különböző képek: a címke eltűnik, a mappa újraolvasása után sem jön vissza. |
| Nagyítás | Ctrl+görgő, + / −, 0 | Az összes másolatot együtt nagyítja; húzással, görgetéssel vagy a nyilakkal mozoghatsz. A **0** a teljes képet mutatja. |
| Előző / következő csoport | Page Up / Page Down | |
| Vissza a rácshoz | Esc | |

Döntés után a következő csoport nyílik meg. Semmi nem törlődik: a többi másolat csak kimarad
az exportból, és a **Ctrl+Z** egy lépésben visszavonja a döntést.

### Kivágás javítása

Kattints duplán egy képre (vagy jelöld ki, és nyomd meg az **Enter**t) a kivágásszerkesztő
megnyitásához.

![A kivágásszerkesztő](images/hu/04-crop-editor.jpg)

- A keretet **húzással** mozgathatod, a sarkainál fogva átméretezheted. Az arány rögzített.
- Billentyűzettel: a **nyilak** mozgatják a keretet (**Shift**-tel gyorsabban), a **+** és
  a **−** méretez, a **Ctrl+←/→** forgatja a képet, a **Page Up / Page Down** az előző vagy a
  következő képre lép, az **Esc** visszavisz a rácshoz.
- A forgatógombok 90°-kal fordítják el a képet.
- Az **Illesztés** dönti el, hogyan tölti ki a kép a nyomatot:
  - **Automatikus**: a fotókat vágja, a képernyőképeket kitölti;
  - **Vágás**: a képet az arányra vágja;
  - **Kitöltés (semmi nem vész el)**: a teljes kép megmarad, a maradék helyet színes sáv
    tölti ki;
  - **Kitöltés, a felesleg levágásával**: kitölt, majd levágja a képben már meglévő sötét,
    üres széleket (például egy videóról készült képernyőkép fekete sávjait).
- A **Vissza automatikusra** elveti a képen végzett módosításaidat.

A sárga **Kis felbontás** sáv jelzi, ha a kivágás túl kicsi az éles nyomathoz az exportprofil
nyomatméretén és DPI-jén, és meg is nevezi mindkettőt. A fájlnév alatt a szerkesztő azt is
mutatja, mekkora nyomatig éles a kivágás ezen a DPI-n, és hány DPI-t kap a profil
nyomatméretén.

### Visszavonás

Minden módosítás visszavonható a **Ctrl+Z**-vel, és újra elvégezhető a **Ctrl+Y**-nal (vagy
a szűrők melletti nyilas gombokkal), amíg a projekt nyitva van. A változások automatikusan
mentődnek, nincs Mentés gomb.

## 4. Nevek és dátumok

![Az elnevezés nézet](images/hu/05-naming.png)

Az **Elnevezés** oldal minden exportálandó képet felsorol a tervezett nevével, a készítés
dátumával és azzal, honnan származik a dátum:

- **EXIF (felvétel)** vagy **EXIF (digitalizálás)**: a fényképezőgéptől, ez a
  legmegbízhatóbb;
- **XMP**: fotószerkesztő programtól;
- **Fájlnév**: a telefonok és csevegőalkalmazások által adott névből, például
  `IMG_20240712_183015.jpg`, `Screenshot_20240712-183015.png` vagy `IMG-20240712-WA0012.jpg`
  (a WhatsApp csak a napot adja meg);
- **Kézi**: te adtad meg;
- **Nincs dátum**: nem talált dátumot.

Az exportált fájlok neve `ééééhhnn_óóppmm.jpg`, így a labor vagy egy képnézegető a
készítés sorrendjében mutatja őket. Az egy másodpercben készült fotók `_2`, `_3`
végződést kapnak.

Minden sorban látszik a kép kicsiben, a jobb oldali panelen pedig a kijelölt kép nagyobban,
mindkettő úgy, ahogy exportálva lesz (elforgatva, ha elforgattad). A kép nagy nézetéhez
nyomd meg a **Szóközt**, kattints duplán a sorára, vagy kattints a képre a panelen. A
nyilakkal az előző vagy a következő képre léphetsz, az **Esc** vagy a **Szóköz** bezárja a
nagy nézetet.

A **dátum nélküli képek** (ilyenek jellemzően a csevegőből mentett képek) megtartják az
eredeti nevüket, így a nyomatok között rossz helyre kerülnének. Dátumot így adhatsz nekik:

1. A **Megjelenítés → Dátum nélküli** szűrővel listázd őket.
2. Jelölj ki egy vagy több képet (a Ctrl- és Shift-kattintás is működik).
3. Válaszd ki a **Nap**ot, és ha akarod, az időt is (`18:30`), majd kattints a **Dátum
   beállítása** gombra. Elég a napot megadni: ilyenkor a név `_000000`-ra végződik.

A **Módosítási idő használata** a fájl módosítási idejét ajánlja fel dátumnak. Csak akkor
használd, ha tudod, hogy helyes: másoláskor vagy letöltéskor ez az idő gyakran megváltozik.
Az **Automatikus dátum** törli a kézzel megadott dátumot.

**Fényképezőgépek órája**: ha egy gép órája rosszul járt (más időzóna, vagy be sem volt
állítva), nyisd le a **Fényképezőgépek órája** részt, és add meg, mennyit kell hozzáadni a
gép képeinek dátumához, például `-1:00` vagy `+2.03:00:00` (nap.óra:perc:mp). A kézzel
megadott dátumokra ez nem hat.

**Kimeneti név**: egy képet kijelölve saját nevet adhatsz neki, majd kattints a **Név
beállítása** gombra. Az alkalmazás azonnal ellenőrzi (a Windows által tiltott karakterek,
kétszer használt név). Az **Automatikus név** visszaállítja a dátum szerinti nevet.

## 5. Exportálás a laborba

![Az exportálás oldal](images/hu/06-export.png)

### A nyomatméret kiválasztása

A **Profil** alatt válaszd ki, milyen méretű nyomatot fogsz rendelni:

- beépített előbeállítások: **10×15 cm (3:2)**, **13×18 cm (7:5)** és **15×20 cm (4:3)**,
  mindegyik 300 DPI-vel;
- vagy adj meg saját méretet a **Nyomatméret és felbontás** alatt. Az **arány** a méretből
  adódik, de külön is beállíthatod.

Az arány a kivágásokat határozza meg, a nyomatméret pedig a *Kis felbontás*
figyelmeztetést. Módosítás után kattints az **Alkalmazás a projektre** gombra: a
kivágások azonnal az új arányt követik. Ha egyes képeket kézzel vágtál ki, az alkalmazás
megkérdezi, hogy igazítsa-e őket az új arányhoz, vagy állítsa vissza automatikusra. Az
**Elvetés** visszaáll a projekt jelenlegi profiljára.

A **Fájl** beállításai a legtöbb laborhoz így jók: JPEG, 95-ös minőség, 4:4:4
színalmintavétel, átalakítás sRGB-be. Csak akkor módosítsd őket, ha a labor mást kér.

**Metaadatok**: az **EXIF megtartása** megőrzi a fényképezőgép adatait az exportált
fájlokban (a tájolás alaphelyzetbe áll, mert a kép már álló helyzetben van); a **GPS-hely
eltávolítása** törli, hol készült a fotó. Ez akkor ajánlott, ha a fájlokat bárkinek
elküldöd.

Ha ugyanezeket a beállításokat más projektben is használnád, adj nekik nevet a **Mentés
saját profilként** alatt, és kattints a **Mentés** gombra.

### Exportálás

1. **Kimeneti mappa**: alapból a fotómappán belüli `_album-manager\export`. A
   **Tallózás…** gombbal másikat választhatsz (a fotómappán kívül), a **Megnyitás** a Fájlkezelőben
   mutatja meg.
2. Olvasd el az összegzést: hány kép kerül exportálásra, melyek maradnak ki, és miért. Ha
   némelyik a profil nyomatméretén nem éri el a profil DPI-jét, az összegzés megmondja,
   hány ilyen van, a **Megmutatás** pedig a *Kis felbontás* szűrővel nyitja meg a rácsot.
3. Kattints az **Exportálás indítása** gombra. A háttérben fut; a **Megszakítás**
   leállítja, félig megírt fájlok nélkül.

#### Újraexportálás javítások után

Az alkalmazás megjegyzi, mit írt a mappába (az `export-manifest.json` fájlban). Ha újra
ugyanabba a mappába exportálsz, az oldal megmutatja, hány kép új, módosult, változatlan és
elavult, az **Exportálás indítása** pedig megkérdezi, hogyan folytassa:

- **Változások írása**: csak az új és a módosult képeket írja meg (más a forrásfájl, a
  kivágás, a forgatás, az illesztés, a név vagy a profil, vagy a fájlt a mappában szerkesztették
  vagy törölték). A változatlan fájlokhoz nem nyúl. A **Mind újraírása** minden képet újra megír.
- Az azonos nevű fájlokat, amelyeket nem az alkalmazás exportja írt, megtartja (azokat a
  képeket kihagyja), hacsak be nem jelölöd a **felülírást**.
- Azoknak a képeknek a fájljai, amelyeket azóta kizártál, átneveztél vagy eltávolítottál,
  *elavultak*: megtarthatod, áthelyezheted egy `obsolete-<dátum>` almappába, vagy törölheted
  őket. Semmi nem törlődik, csak ha így választasz.
- Ha bejelölöd **az új és módosult fájlok másolását**, egy `changes-<dátum>` almappába is
  bekerülnek, így csak azokat küldheted el a laborba.

![Egy exportálás eredménye](images/hu/07-export-done.png)

Az exportálás után minden fájlt ellenőriz: az arányt, a tájolást és a méretet. Az eredmény
az oldalon látszik, és bekerül a kimeneti mappában lévő `export-report.csv` fájlba (Excelben
megnyitható), képenként egy sorral, benne azzal is, hány DPI-t kap a kép a nyomatméreten. Az **Ellenőrzés** később újra átnézi a mappát, a
**Riport megnyitása** megnyitja a CSV-t.

### A fájlok elküldése a laborba

Töltsd fel a kimeneti mappa tartalmát a laborba (a weboldalán vagy az alkalmazásában), vagy
másold pendrive-ra. Rendeléskor:

- ugyanazt a nyomatméretet válaszd, mint a profilodban (például 10×15 cm);
- ha a labor felkínálja a saját automatikus vágását vagy „kitöltését”, kapcsold ki: a képek
  már a megfelelő arányúak;
- ha a labor a keretről kérdez, a keret nélküli nyomatot válaszd.

## Beállítások és súgó

![Beállítások](images/hu/08-settings.png)

A **Beállítások** (fogaskerék bal alul) alatt a nyelvet állíthatod be, a **Névjegy** alatt
pedig az alkalmazás verziója és linkek láthatók: ez az útmutató, az új verziók és kiadási
megjegyzések, valamint az oldal, ahol hibát jelenthetsz vagy ötletet küldhetsz.

## Kérdések

**Módosulnak a fotóim?**
Nem. Az Albumkezelő csak olvassa őket. Csak a projektfájlt és az exportált fájlokat írja.

**Áthelyezhetem a fotómappát?**
Igen, az `_album-manager` mappájával együtt. A projektfájl magához képest keresi a fotókat.

**Mi történik, ha később új fotókat teszek a mappába?**
A projekt következő megnyitásakor bekerülnek, és a háttérben elemzésre kerülnek.

**Hol vannak a saját profiljaim és beállításaim?**
A `%LOCALAPPDATA%\AlbumManager` mappában (csomagként telepítve a Windows az alkalmazás saját
tárhelyén tartja őket). Az alkalmazás eltávolítása ezeket is törli; a fotóid, a projektjeid
és az exportjaid megmaradnak.

**Valami nem működik.**
Jelezd a [hibabejelentő oldalon](https://github.com/fendre8/album-manager/issues) (a
**Beállítások → Névjegy** alatt is elérhető). Személyes fotót soha ne csatolj a
bejelentéshez.
