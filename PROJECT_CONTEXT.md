# Galileo Trading -- projektový kontext pro GPT / GitHub Copilot

Tento dokument popisuje cíle, současný stav a důležitá technická
rozhodnutí projektu **Galileo Trading**. Před prováděním změn nejprve
prozkoumej aktuální zdrojový kód. Tento dokument je kontext, nikoli
důkaz, že každá popsaná funkce už je v projektu implementována.

## 1. Základní pravidla spolupráce

1.  **Nejdříve analyzuj, potom měň.** Před úpravou projdi související
    soubory a popiš, jak současné řešení funguje.
2.  **Nevymýšlej existující stav.** Rozlišuj mezi hotovou funkcí,
    částečnou implementací, UI prototypem a plánem.
3.  **Nedělej zbytečně rozsáhlé refaktoringy.** Měň jen to, co je nutné
    pro zadaný úkol. Zachovávej funkční části.
4.  **Nevymýšlej pravidla obchodní strategie.** Pokud chybí přesná
    definice, nejprve polož konkrétní otázky.
5.  **Po změně sestav projekt.** Oprav chyby a relevantní warningy,
    pokud je to součást zadání. Uveď přesný výsledek buildu.
6.  **Neoznačuj neotestovanou funkci za funkční.** U API uveď, co bylo
    skutečně ověřeno a co zůstává neověřené.
7.  **Bezpečnost:** nikdy nevypisuj Client Secret, access/refresh tokeny
    ani jiné přihlašovací údaje do logu, konzole, chatu nebo zdrojového
    kódu.
8.  **Obchodní příkazy:** ruční i poloautomatický příkaz je povolen pouze
     pro demo účet, po explicitním potvrzení uživatele a s ověřenými
     objemovými metadaty; chyby a stav potvrzení musí být zobrazeny.
     Signálový monitor může navrhnout pouze otevření obchodu; Auto samo
     příkazy neposílá a uzavírání pozic není implementováno.

## 2. Technologie a cílové prostředí

-   C# Windows Forms.
-   .NET 10.
-   Visual Studio 2026.
-   cTrader Open API, oficiální .NET SDK `cTrader.OpenAPI.Net`.
-   SQLite přes `Microsoft.Data.Sqlite` (v projektu byla aktualizována
    na verzi 11.0.1; ověř aktuální `.csproj`).
-   DPAPI přes `System.Security.Cryptography.ProtectedData` (v projektu
    byla aktualizována na verzi 11.0.1; ověř aktuální `.csproj`).
-   Cílová platforma Windows x64.
-   Publikování jako self-contained single-file EXE.
-   Název aplikace: **Galileo Trading**.

### WinForms Designer -- důležitý požadavek

Uživatelské rozhraní musí zůstat standardně editovatelné ve Visual
Studio WinForms Designeru:

-   oddělené soubory `FormName.cs`, `FormName.Designer.cs` a `.resx`,
    pokud je pro daný formulář potřeba;
-   inicializace ovládacích prvků v `InitializeComponent()` v souboru
    Designeru;
-   veřejný bezparametrický konstruktor formuláře, který pouze volá
    `InitializeComponent()`; aplikační služby a síťové API inicializuj až
    v runtime konstruktoru;
-   události připojené v `.Designer.cs`;
-   dvojklik na tlačítko nebo ovládací prvek v Designeru má otevřít
    odpovídající event handler;
-   nevytvářej celé formuláře dynamicky v kódu, pokud to není výslovně
    požadováno.

## 3. cTrader Open API -- ověřený stav

Uživatel má cTrader účet na `https://app.ctrader.com/` a vytvořil
aplikaci na `https://openapi.ctrader.com/`. Spotware aplikaci schválil.

Registrovaná OAuth Redirect URI:

`http://127.0.0.1:43821/`

Jde o lokální loopback adresu. Veřejná IP adresa není potřeba.

V předchozím testování bylo úspěšně ověřeno:

-   OAuth přihlášení otevřením prohlížeče;
-   autorizace Open API aplikace;
-   připojení k demo serveru;
-   nalezení a autorizace demo obchodního účtu Pepperstone;
-   načtení 443 aktivních instrumentů;
-   stažení historických XAUUSD M1 dat;
-   uložení historických dat do SQLite.

Při jednom úspěšném testu bylo staženo 1 376 M1 svíček za poslední tři
dny. V logu se objevoval demo login `5983376`, account ID `49801496` a
symbol ID `41`. **Tyto hodnoty jsou pouze historické výsledky testu.
Nikdy je nehardcoduj.** Vždy používej hodnoty získané z API.

Otevřené pozice se načítají přes `ProtoOAReconcileRes` po přihlášení a
ručně ze záložky Otevřené obchody. Aktuální cena se zobrazuje z cTrader
spot streamu; přímé P/L není SDK 1.4.4 dostupné a aplikace jej neodhaduje.
Tuto funkcionalitu je stále třeba ověřit proti živému demo účtu.

### Přihlašovací údaje a OAuth

-   Uživatel má vlastní Client ID a Client Secret.
-   Nikdy nepožaduj, aby je uživatel vkládal do chatu.
-   Client Secret a tokeny ukládej bezpečně, přednostně pomocí Windows
    DPAPI.
-   Nikdy je neloguj.
-   Ošetři expiraci tokenu, obnovu tokenu, odvolanou autorizaci a chyby
    spojení.
-   Rozlišuj připojení k Open API serveru a autorizaci konkrétního
    obchodního účtu.
-   OAuth `scope=accounts` je pouze pro čtení; ruční demo příkaz vyžaduje
    `scope=trading` a zároveň `ProtoOAAccessRights.FullAccess`. Po změně
    scope je nutné použít Znovu autorizovat, protože refresh token zachová
    dřívější oprávnění. Aplikace vypisuje obě oprávnění do logu.
-   Nehardcoduj account ID, symbol ID ani jiné hodnoty závislé na účtu.

## 4. Umístění konfigurace a single-file EXE

`AppDataPathResolver` používá cestu odvozenou od `Environment.ProcessPath`,
tedy od skutečně spuštěného EXE, nikoli dočasnou extrakční složku
`AppContext.BaseDirectory` u single-file aplikace. Pro nové soubory se
použije zapisovatelný adresář vedle EXE, jinak
`%LOCALAPPDATA%\GalileoTrading`. Při výběru se ale nejprve zohlední všechny
existující kopie každého souboru samostatně, takže dřívější LocalAppData
fallback nepřestane být používán jen proto, že je adresář vedle EXE nově
zapisovatelný.

Pokud existují obě kopie konfigurace, porovnají se přesné bajty; databáze se
porovnávají přes konzistentní SQLite Backup API snapshot včetně potvrzených
změn ve WAL. Shodné kopie mají přednostně umístění vedle EXE, pokud lze
konkrétní soubor i adresář bezpečně otevřít pro zápis; jinak se použije
shodná dostupná kopie ve fallbacku. Rozdílné nebo neověřitelné kopie zastaví
start a chyba uvádí obě úplné cesty. Aplikace nic neslučuje, nepřepisuje,
neodstraňuje ani automaticky nepřesouvá. Samotná zapisovatelnost adresáře
nestačí: kontroluje se také existující soubor. Pokud jediné existující úložiště
nelze bezpečně použít, start skončí chybou místo přechodu na potenciálně
zastaralou kopii.

Chybějící konfigurace znamená novou výchozí konfiguraci. Poškozený/nečitelný
JSON vyvolá explicitní chybu; původní soubor zůstává zachován a uložení je
povoleno až po úspěšném načtení. Uložení používá dočasný soubor a atomickou
náhradu. Při nahrazení existujícího souboru se zachovává jeho vlastní ACL a
vlastník. Pokud uložení při zavírání formuláře selže, aplikace nabídne opakování
nebo zrušení zavření. Povolena je pouze jedna spuštěná instance aplikace; druhá
instance zobrazí upozornění a skončí. Před migrací SQLite databáze se nadále
vytváří ověřená záloha.

## 5. Historická tržní data a SQLite

Historická data se ukládají do SQLite pro grafy, indikátory, analýzu a
backtesting. `HistoryDatabase.InitializeAsync` vytvoří nebo upgraduje schéma
Verze schématu je v `PRAGMA user_version`;
současná struktura je verze 2 a migrace existující databáze probíhá
transakčně po vytvoření ověřené zálohy. Databáze používá WAL a omezený retry
pouze pro SQLITE_BUSY/SQLITE_LOCKED. Úložiště přijímá definované identifikátory
timeframe, ale agregace vyšších timeframe zde implementována není.

Požadované časové rámce:

  Označení   Význam
  ---------- ----------
  M1         1 minuta
  M5         5 minut
  M15        15 minut
  M30        30 minut
  H1         1 hodina
  H2         2 hodiny
  H12        12 hodin
  D2         2 dny
  W1         1 týden
  MN1        1 měsíc

Pozor na rozdíl mezi `M1` (jedna minuta) a `MN1` (jeden měsíc).

První verze pracuje s M1 OHLC. Ticková data by byla přesnější, ale
uživatel pro první simulace souhlasí s použitím M1, pokud bude omezení
jasně uvedeno.

### Pravidla pro data

-   Časové značky ukládej v UTC.
-   V UI zobrazuj lokální čas Windows.
-   Ověř přesné typy a podporované timeframe v používané verzi SDK.
-   Pokud se timeframe agregují z M1, dělej to konzistentně a s ohledem
    na časové hranice a obchodní seance.
-   H2 a D2 lze případně agregovat z M1, pokud to bude vhodné a správně
    definované.
-   Opakované stahování musí být idempotentní, bez duplicit.
-   Vhodný je unikátní klíč symbol + timeframe + čas svíčky (podle
    konkrétního návrhu schématu).
-   Ošetři dávkování API, limity, výpadky, mezery a částečně staženou
    historii.
-   UI má zobrazovat nejstarší a nejnovější dostupnou svíčku, počet
    svíček a případné mezery.
-   Nezaměňuj čas serveru, UTC a lokální čas.

### Omezení backtestu s M1

Z M1 OHLC nelze rekonstruovat přesné pořadí pohybů uvnitř jedné minuty.
Pokud jedna svíčka zasáhne SL i TP, nelze z OHLC určit, co nastalo
první. Backtest musí mít jasně definované konzervativní pravidlo nebo
takový případ označit jako nejednoznačný. Nesmí předstírat přesnost
tickových dat.

## 6. Instrumenty -- katalog, oblíbené a sledování

API vrací velký katalog instrumentů (v testu 443 aktivních). Je nutné
rozlišovat:

1.  **Všechny instrumenty** -- katalog získaný z API.
2.  **Oblíbené** -- uživatelem vybraná podmnožina.
3.  **Sledovat** -- instrumenty, pro které se mají načítat/aktualizovat
    data.
4.  **Auto** -- instrumenty, pro které by v budoucnu mohla být povolena
    automatická strategie.

Požadované chování:

-   Uživatel nejprve vybere instrument jako oblíbený.
-   Teprve potom lze pro oblíbený instrument povolit Sledovat a Auto.
-   Odebrání z oblíbených automaticky vypne Sledovat i Auto.
-   Ostatní nastavení a historická data při odebrání z oblíbených
    zachovej.
-   Každý instrument musí používat skutečné symbol ID a metadata z API.
-   Nehardcoduj seznam instrumentů, jejich ID, obchodní specifikace ani
    objemová metadata (minimum, maximum a krok).
-   Umožni vyhledávání a filtrování katalogu.
-   Při startu preferuj zobrazení oblíbených instrumentů; pokud žádné
    nejsou, zobraz všechny nebo nabídni výběr.
-   Auto má individuální přepínač pro každý instrument.
-   Existuje také globální vypínač Auto. Jeho vypnutí nesmí přepsat
    individuální nastavení jednotlivých instrumentů.
-   Přepínač Auto sám o sobě obchodní příkazy neposílá. Při současném
     globálním povolení, Auto a Schvalovat lze otevřít okno monitoru, který
     čte spot stream, skládá dokončené M1 svíčky a průběžně vyhodnocuje
     zvolenou strategii. Každý nový vstupní signál vyžaduje samostatné
     potvrzení; odmítnutí pokračuje ve sledování.
-   Ruční demo formulář pro MARKET BUY/SELL vyžaduje čerstvý spot quote,
     OAuth `SCOPE_TRADE`, účetní `FULL_ACCESS`, platný objem v rozsahu
     min/max a podle kroku API metadat, povinný Stop Loss a explicitní
     potvrzení. Poloautomatický monitor vyžaduje stejné obchodní oprávnění,
     demo účet, EUR účet a úplná objemová metadata.
-   Monitor načítá otevřené pozice před návrhem, počítá limit souběžných
     pozic pro instrument a po potvrzení znovu kontroluje limit i odhad
     marže oproti zůstatku sníženému o již použitou marži. API požadavek
     limit kontroluje znovu bezprostředně před příkazem. Monitor pozice
     automaticky nezavírá.
-   SL/TP návrhy jsou orientační odhad z marže a efektivní páky, nikoli
     přesný brokerový výpočet peněžního rizika; jejich skutečné provedení
     i otevření pozice musí být ověřeno uživatelem na demo účtu.

## 7. Objem, marže, SL a TP

Uživatel chce nastavovat **marži v EUR na jeden obchod**, například 100
EUR. Nejde o nominální hodnotu pozice.

-   UI má zobrazovat a umožnit zadat marži v EUR.
-   Minimální objem a krok objemu načítej z API metadat instrumentu.
-   cTrader pole `LotSize` je podle Open API dokumentace velikost lotu v centech.
     Aplikace převede `LotSize / 100` na API units na jeden lot i na ekonomickou
     velikost kontraktu. Pole `Volume` reprezentuje Open API units a počet lotů
     se vypočte jako `Volume / API_units_na_lot`. Pokud `LotSize` chybí nebo není
     dělitelné 100, výpočet se odmítne místo univerzálního fallbacku. Minimum,
     maximum a krok se validují proti konkrétnímu symbolu.
     Reálné zadání objemu a příkazu je třeba ověřit na demo účtu.
-   Monitor při prvním spuštění odhaduje marži pro platné objemy v rozsahu
     instrumentu a volí největší objem, jehož konzervativní BUY/SELL marže
     nepřekračuje strategickou marži; ruční volbu lotů ukládá do konfigurace.
     Odhad se před návrhem a po potvrzení ověřuje pro konkrétní směr.
-   Simulace a optimalizace mapují procento kapitálu na cílovou marži,
     vybírají objem podle API odhadu marže a platného rozsahu/kroku šarže,
     a každý optimalizační kandidát nese odpovídající objem i instrumentová
     finanční metadata. V záhlaví a výsledcích optimalizace se zobrazují šarže
     i odhad marže. Jde o aktuální cTrader odhad použitý pro historickou
     simulaci, ne historickou marži z konkrétního dne; sizing je podporován
     pouze pro EUR účet, protože ExpectedMargin je v měně depozitního účtu.
-   Nepředpokládej univerzální páku ani univerzální velikost lotu.

SL a TP se zadávají v peněžní hodnotě EUR, například: - SL = 5 EUR; - TP
= 10 EUR.

Převod peněžní hodnoty na cenové úrovně musí zohlednit: - BUY/SELL; -
objem pozice; - specifikaci instrumentu; - měnu účtu a měnové převody; -
aktuální kurz a případné konverzní poplatky; - pravidla a omezení
brokera.

Nepoužívej jeden zjednodušený vzorec pro všechny instrumenty. Výpočty
ověř na demo účtu a jasně odděl výpočetní logiku od UI.

## 8. Obchodní hodiny

Obchodní hodiny by měly být získávány z API schedule/metadata, včetně
časové zóny a případných výjimek. Než je implementuješ, ověř přesnou
strukturu a dostupnost v používané verzi SDK.

Neodvozuj obchodní hodiny jen z lokálního času počítače. Ošetři změny
letního/zimního času, víkendy, svátky a instrument-specifické přestávky,
pokud je API poskytuje.

## 9. Strategie

Uživatel očekává různé strategie pro různé instrumenty.

Architektura má umožnit: - více typů strategií; - přiřazení vlastní
strategie každému instrumentu; - individuální parametry pro každý
instrument; - větší a proměnlivý počet parametrů bez nutnosti přidávat
pevný sloupec do databáze pro každý nový parametr.

První strategie „Pokračování v trendu“ otevře BUY při růstu Close M1 od minima
klouzavého referenčního okna o zadaný odhadovaný zisk EUR při plánované marži;
pokles od maxima obdobně otevírá SELL. Signál se vyhodnotí ihned, jakmile je k
dispozici předchozí referenční svíčka; algoritmus nečeká na celé časové okno.
Druhá strategie „Vstup po obratu“ nejprve sleduje růst od minima nebo pokles od
maxima o první zadaný pohyb EUR, poté sleduje dosažené maximum/minimum a při
opačném pohybu o druhý zadaný pohyb EUR otevírá obchod proti prvnímu směru. Obě
fáze musí nastat v rámci maximálního stáří od první referenční svíčky.
Referenční okno může zahrnout dobu předchozího obchodu; jinak se po uzavření
obchodu začne měřit znovu. Výstupy jsou Take Profit a trailing SL, bez pevného SL.

Před odesláním skutečného obchodního příkazu je stále nutné potvrdit přesná
pravidla, včetně zpracování gapů, M1 svíček zasahujících více úrovní a
obchodních hodin.

### 9.1 Backtesting M1

Strategie „Pokračování v trendu“ sleduje oba směry: pohyb od minima v
referenčním okně nahoru otevírá BUY, pohyb od maxima dolů otevírá SELL. Vstupní
práh je odhadovaný zisk v EUR při plánované marži. Signál se vyhodnotí při první
svíčce s dostupnou předchozí referencí, bez čekání na naplnění celého lookback
okna.
Strategie „Vstup po obratu“ nejprve čeká na růst od minima nebo pokles od maxima
o parametr „První pohyb pro vstup (EUR)“. Poté zaznamenává příznivý extrém a
otevře obchod proti prvnímu směru, jakmile Close následně ustoupí od tohoto
extrému alespoň o „Druhý pohyb pro vstup (EUR)“. Při prvním pohybu dolů a návratu
nahoru otevře BUY; při prvním pohybu nahoru a návratu dolů otevře SELL. Obě fáze
musí nastat v rámci maximálního stáří od původní referenční svíčky. Prahy se
převádějí na EUR při zadané marži a páce a při signalizaci se odečítá zadaný
spread. Marže se zadává jako procento volného kapitálu simulace a před výpočtem
se převádí na částku EUR. Obě strategie sdílejí řízení výstupů Take Profit a trailing SL v EUR

(hodnota 0 vypne daný výstup). Trailing SL je kladná vzdálenost od nejlepšího
čistého P/L od okamžiku otevření pozice; výchozí maximum je P/L po započtení
vstupního spreadu. Stop může uzavřít obchod i ve ztrátě, pokud pokles od maxima
dosáhne zadané vzdálenosti.
Marže se zadává jako procento volného kapitálu simulace a pro výpočet se
převádí na částku EUR; starší částky marže se migrují na procento podle volného
kapitálu. Aktivní pozice rezervují marži a dostupná marže zohledňuje i průběžný
nerealizovaný P/L.
SDK 1.4.4 přímo nevrací FreeMargin ani Equity. Kapitál simulace proto používá
skutečnou FreeMargin jen tehdy, pokud ji API skutečně poskytne; jinak lze použít
výhradně odhad `Balance - UsedMargin`, pokud jsou Balance i kompletní marže všech
pozic ověřené a nejsou přítomny čekající příkazy. UsedMargin je v tomto případě
odvozený součet marží pozic, nikoliv account-level pole. Pokud výpočet není
bezpečný nebo kapitál není kladný, simulace se odmítne; Balance ani pevná částka
se za volnou marži nevydávají. Zdroj i údaje účtu se ukládají do JSON snapshotu.
Výsledek se nesmí vydávat za přesný
tickový výsledek. Otevřené pozice na konci historie se zahrnou poslední cenou
(mark-to-market) a drawdown počítá i jejich průběžný P/L. Po startu historie i
po resetu reference se signál vyhodnotí ihned po uzavření první svíčky, která má
alespoň jednu předchozí referenční svíčku; algoritmus nečeká na celé lookback
okno. BUY minimum a SELL maximum se udržují nezávisle v klouzavém okně.
Obě počáteční reference se zakládají na Open první svíčky; reference pro signál
používá pouze dokončené předchozí svíčky, aby High/Low aktuální svíčky nemohlo
zpětně vytvořit signál. TP i trailing SL se vyhodnocují z M1 High/Low a výstupní cena odpovídá přesné ceně limitu. V každé svíčce se nejprve aktualizuje dosavadní nejlepší P/L z příznivého extrému, poté se ověří trailing SL proti nepříznivému extrému a nakonec TP; při zásahu obou limitů v jedné M1 svíčce má přednost SL. Toto konzervativní pravidlo řeší nejisté pořadí intrabar pohybů. Trailing SL je aktivní od vstupu: nejlepší P/L se inicializuje na P/L po započtení vstupního spreadu a reference ceny se posouvá při novém maximu. Obchod se uzavře, pokud pokles od nejlepšího P/L dosáhne kladně zadané vzdálenosti trailing SL; tím lze omezit ztrátu i před dosažením zisku. Výstup se provede za vypočtenou cenu stopu.
Grid zobrazuje cenu i čas první vstupní reference, u strategie obratu také cenu a čas druhé reference (extrému před vstupem), čas a cenu nejlepšího P/L použitého při uzavření na trailing SL, referenci trailing stopu a nejvyšší průběžný zisk a ztrátu. V grafu je první reference oranžová, druhá fialová a maximum trailing SL modře označené s cenovým popiskem; čas maxima trailing SL je v gridu modře zvýrazněn. Duplicitní výstupní hodnota v EUR je nahrazena jediným čistým výsledkem obchodu.
Páka účtu se z API zobrazí samostatně. Účetní i dynamické páky cTraderu jsou
v API vyjádřeny v setinách (např. hodnota 2500 znamená 25:1); obě se před
porovnáním převádějí na běžný poměr. U instrumentu s dynamickým leverage
profilem používá backtest nejnižší hodnotu tierů omezenou pákou účtu, což je
konzervativní ochrana proti nadhodnocení, nikoli přesný výpočet tieru pro
konkrétní objem. Spread se zadává ručně v pipech (cTrader jej typicky zobrazuje
v pipech); při připojení se načítá `PipPosition` a spread se pro simulaci
převádí na cenu instrumentu. cTrader Open API metadata instrumentu neposkytují
pevný spread; aktuální bid/ask odebírá živý spot stream pouze v ručním demo
obchodním formuláři. Backtest stále nemá historický bid/ask. Proto se typický
spread zadává ručně v pipech ve sloupci instrumentu na záložce Oblíbené a simulace jej
odtud načítá; jde o pevný předpoklad, nikoli historickou kotaci. Backtest aplikuje
polovinu spreadu při vstupu a výstupu; grid obchodů
zobrazuje odhad nákladu celého spreadu v EUR vedle swapu. Měny kotace se mapují z
asset ID a kódu assetu cTrader; pro rozdílnou měnu kotace a EUR účet simulace
načte přímý nebo obrácený měnový symbol podle asset ID a použije jeho historické
M1 Close kurzy zarovnané podle času. Obrácený pár se matematicky invertuje.
Poslední dostupný historický kurz se při chybějících svíčkách nebo svátcích
přenáší (carry-forward) až do vydání dalšího kurzu, maximálně sedm dní. Budoucí kurz se nikdy nepoužije;
chybějící kurz před první dostupnou svíčkou stále zastaví výpočet. Aktuální/ruční
kurz se nikdy nepoužívá jako náhrada historického. Převodní M1 řada se sdílí v
existující tabulce `Candles` pod ID konverzního symbolu a účtu. Tabulka
`CandleCoverage` ve schématu v2 zaznamenává i úspěšně načtené intervaly bez
svíček, aby se stejné prázdné období znovu nestahovalo. Starší uložené FX svíčky
se znovu používají. Běžná simulace ani optimalizace FX M1 historii nestahují:
načtou dostupné řádky z SQLite a nepokryté coverage intervaly pouze vykážou.
FX řada se načte jednou a stejná instance se předává všem optimalizačním
kandidátům. Historii lze doplnit při běžném startovním backfillu nebo servisním
dočtením sledované historie na Konfiguraci. Cache je append-only; odlišná svíčka na překryvném
času způsobí explicitní konflikt místo tichého přepsání. Automatická TTL ani
uživatelské invalidování cache zatím není podporováno; před načtením opravených
historických dat je nutné cíleně odstranit jejich coverage i odpovídající
svíčky, jinak se korekce nesmí tiše přijmout. Grid obsahuje ceny instrumentu i ceny exekuce. Pokud je limit
souběžných obchodů plný, signálový extrém se nespotřebuje a lze jej otevřít po
uvolnění slotu, pokud podmínka stále platí. Použitý extrém se eviduje podle
konkrétní M1 svíčky a směru otevřeného obchodu. Historická M1 data se ukládají
do SQLite pro sledované oblíbené instrumenty. Běžný backtest načte vybraný
instrumentový UTC interval z SQLite jednou, v paměti ověří jeho stav pomocí
uložené coverage a nepoužívá historické cTrader API, opravné stahování ani
automatický diagnostický export. Optimalizační kandidáti sdílejí stejnou
načtenou sadu svíček; strategie nedostává rezervní svíčky před vybraným obdobím.
Neověřitelný stav zůstává `Unverifiable`; chybějící obchodní minuty se
neodvozují pouze z kalendáře. Při prokázaném `Incomplete` se uživatel rozhodne,
zda pokračovat jen s uloženými svíčkami, nebo historii nejprve doplnit na
Konfiguraci. Tlačítko „Diagnostika / oprava M1“ ve formuláři backtestu
samostatně zachovává before/after export, opravu a porovnání proti aktuálním
M1 datům cTraderu.

Konfigurace obsahuje konkrétní datum začátku historie. Nové instrumenty
začínají stahovat od tohoto data; existující instrumenty se při automatickém
nebo servisním backfillu načítají od nejnovějšího uloženého M1 bodu. Formulář backtestu ukládá datum simulace od/do
a načítá včetně celého koncového dne; pro reprodukovatelné srovnání je nutné
ponechat stejný interval i stejný uložený rozsah M1 dat. Parametry a interval
strategie se ukládají ke konkrétnímu oblíbenému instrumentu; formulář nabízí
počet souběžných obchodů. Výchozí
hodnota je jeden otevřený obchod. Typ strategie je uložen jako identifikátor
strategie; podporováno je pokračování v trendu a vstup po obratu. Parametry jsou
ukládány odděleně pod prefixem příslušné strategie. Optimalizace je deterministická
pro stejné svíčky a nastavení a provádí vyčerpávající prohledání pevné mřížky
kandidátů, nikoli odhad hodnot učením:
marže je 50/100/150 % aktuální hodnoty (oříznutá volným kapitálem), počet
souběžných obchodů 1/2/3, první pohyb 2/5/10 EUR, stáří reference 5/15/60 min,
TP 5/10/20 EUR a trailing SL 2/5/10 EUR. Pro vstup po obratu se navíc testuje
druhý pohyb 2/4/8 EUR, tedy až 2187 kombinací; trendová strategie má až 729.
Je-li nastaven nižší limit, kandidáti se vzorkují rovnoměrně přes celou mřížku;
hodnota 729 je součin šesti tříprvkových parametrů trendové strategie, nikoli
počet optimalizačních iterací odhadovaných algoritmem. Hodnoty nad počtem
kandidátů nepřidají nové kombinace; pro širší hledání je třeba rozšířit mřížku.
V každé simulaci zůstávají spread, páka, swapy a nastavení reference pevné.
Formulář má dvousloupcové parametry nastavené v Designeru a oddělovací splitter před souhrnem výsledku.
Časové údaje v gridu se převádějí z UTC na lokální čas stejně jako popisky grafu.
Výsledky jsou řazeny podle výnosu a následně úspěšnosti a zobrazují všechny
otestované kombinace. Vybraný řádek lze tlačítkem přenést do parametrů simulace.

Hlavní i backtestové okno ukládají
pozici, velikost a příznak maximalizace. Backtest ukládá poměry i pixelové pozice všech splitterů při zavření dialogu a
konfiguraci ihned persistuje; při obnově použije uloženou pozici pro stejné
maximalizované/normalizované okno, jinak uložený poměr. Ukládá také šířky
obchodních/optimalizačních sloupců; dělící poměr parametrů a textového výsledku
se také ukládá. Hlavní okno ukládá šířky sloupců

instrumentů, oblíbených, otevřených obchodů i historie. Před opakovanou simulací
se uloží aktuální šířky obchodního/optimalizačního gridu, takže jejich uživatelské
změny po otevření formuláře nejsou výpočtem simulace přepsány. Splittery a oba
výsledkové gridy jsou deklarovány přímo ve WinForms Designeru. Parametry jsou
ve scrollovatelné oblasti horního panelu vodorovného splitteru. Akční tlačítka
jsou v pevné spodní liště horní oblasti a stav s výsledkovým souhrnem v
samostatném pravém panelu; při změně splitteru zůstávají viditelné. Horní panel
splitteru je při změně velikosti okna pevný, takže se zvětšuje pouze spodní část.
Editační pole a popisky jsou zarovnány v tabulkovém layoutu. Graf používá M1
data, umožňuje zoom kolečkem a vodorovný posun; při zoomu
přesune mimo záběr vybraný obchod do středu a při překreslení používá
vzorky podle rozlišení. Tažením levým tlačítkem lze v grafu změřit dva body;
hint zobrazí jedinou kladnou absolutní hodnotu hrubého pohybu v EUR, bez spreadu
a swapu, pro marži vybraného obchodu a použitou páku. Sazby,
typ výpočtu, čas/interval rolloveru, víkendové účtování a den trojitého swapu
se načítají z metadat cTraderu. Obnovení instrumentů nepřepíše dříve uložené
swapové hodnoty, pokud je API v aktuální odpovědi vynechá. Stav simulace vypíše
konkrétní chybějící povinná metadata; bez sazeb nebo typu výpočtu se pokračuje
bez swapu, při chybějících doplňkových údajích se výslovně označí použití výchozích
hodnot. Nepodporovaný neprázdný typ je chyba. Výpočet P/L je aproximace: používá nominální expozici marže × páka a
poměrnou změnu ceny; nominální expozice se zobrazuje i v gridu obchodů.
Výpočet neprovádí historickou konverzi měny instrumentu do
EUR, nezahrnuje poplatek brokera ani swap-free administrativní poplatky a
nedopočítává přesné objemy z API očekávané marže. Proto jej nelze považovat za
přesnou reprodukci cTrader P/L. Wheelem zůstává
ovládán zoom.

## 10. Hlavní okno -- schválené záložky

Uživatel schválil následující postupné členění hlavního okna:

1. Otevřené obchody
2. Oblíbené
3. Instrumenty
4. Účet
5. Konfigurace

Po startu se aplikace pokusí použít uložený refresh token a načíst informace z cTraderu. Bez uloženého tokenu zůstane přihlášení ruční.

### 10.1 Instrumenty

-   katalog instrumentů;
-   ID a kód/název instrumentu;
-   rychlé filtrování;
-   přidání do oblíbených.

### 10.2 Oblíbené

-   seznam pouze oblíbených instrumentů;
-   přepínače Sledovat a Auto;
-   marže v EUR;
-   SL v EUR;
-   TP v EUR;
-   pojmenování strategie a parametrů bez automatických obchodních příkazů;
-   ruční vstup „Otevřít obchod“ pouze na demo účtu, s nezávislým potvrzením;
-   odebrání z oblíbených při zachování historických nastavení.

### 10.3 Účet

Zobrazovat údaje získané z API, například: - balance; - equity; - used
margin; - free margin; - realized P/L; - unrealized P/L.

Aktuální implementace načítá Balance přes `ProtoOATraderRes`, pozice a jejich
Used Margin přes `ProtoOAReconcileRes` a měnu účtu přes `ProtoOAAssetListRes`.
SDK 1.4.4 neobsahuje typované třídy pro
`ProtoOAGetPositionUnrealizedPnLReq/Res`; požadavek a odpověď proto používají
protobuf envelope `ProtoMessage` a dokumentovaná payload ID 2187/2188. Parser
ověřuje povinné `AccountId`, `MoneyDigits`, `PositionId` a obě částky. P/L se
přiřazuje pouze podle PositionId; duplicity, chybějící či neočekávané pozice,
timeout a API chyby nechávají P/L jako nedostupný. Úspěšný reconcile bez
otevřených pozic potvrzuje nulový součet.

Equity se odvozuje jako Balance + kompletní Net Unrealized P/L; Free Margin
jako Equity − ověřená Used Margin; Margin Level jako Equity / Used Margin × 100
(není definován při nulové marži). Odvozené hodnoty jsou označené zdrojem.
Used Margin se nepovažuje za úplnou, pokud existují čekající příkazy nebo
chybí marže/MoneyDigits některé pozice. Backtest dostává stejné informace a
nepoužije odhad Balance − Used Margin, pokud jsou otevřené pozice a jejich P/L
není ověřen. Net Unrealized P/L podle protokolu nezahrnuje potenciální
uzavírací komisi. Rozlišuj měnu účtu a případné převody do EUR.

### 10.4 Otevřené obchody

Načítat aktuální otevřené pozice z API. Požadovaná pole: - ID pozice; -
instrument; - BUY/SELL; - objem; - čas otevření; - vstupní cena; -
SL/TP; - aktuální P/L.

Požadavky: - ruční tlačítko Refresh; - později lze doplnit aktualizaci
přes API eventy; - rozlišovat pozici od pending orderu; - zobrazit stav
načítání a chyby; - ověřit správný účet a prostředí (demo/live). Přehled otevřených pozic zůstává read-only a načítá se po přihlášení
nebo tlačítkem Obnovit. Aktuální cena je z cTrader spot streamu; hrubý i čistý
nerealizovaný P/L se načítá read-only požadavkem a zobrazuje pouze při úplné
jednoznačné odpovědi. Ruční demo MARKET
order je dostupný samostatným formulářem z Oblíbených a vyžaduje explicitní
potvrzení.

### 10.5 Konfigurace

-   Client ID;
-   Client Secret (maskovaný, bezpečně uložený);
-   OAuth přihlášení;
-   stav připojení;
-   stav autorizace účtu;
-   vybraný účet a prostředí;
-   nastavení stahování historie.

## 11. Doporučené architektonické zásady

Při práci s existujícím projektem nejprve zjisti, jaké vrstvy už
existují. Pokud je to vhodné, drž odpovědnosti oddělené:

-   UI / WinForms formuláře;
-   aplikační služby a orchestrace;
-   cTrader API klient a mapování zpráv;
-   perzistence / SQLite;
-   konfigurace a zabezpečení;
-   doménové modely a výpočty;
-   strategie a backtesting.

Nevytvářej zbytečně složitou architekturu ani nové vrstvy jen pro jejich
vlastní existenci. Důležité je, aby UI neobsahovalo obchodní výpočty a
aby API/persistence logika nebyla pevně svázána s formulářem.

Asynchronní síťové a databázové operace nesmí blokovat UI thread. Ošetři
cancellation, timeouty, opakování požadavků a korektní odpojení.
Neprováděj souběžné požadavky na stejný stav bez jasné synchronizace.

## 12. Testování a bezpečnost

Před změnou zjisti, zda existují testy a jak se projekt sestavuje. U
kritických výpočtů preferuj jednotkové testy.

Minimálně ověř: - build Debug a/nebo Release podle zadání; - OAuth a
připojení; - chování při odpojení a obnovení spojení; - expiraci
tokenu; - výběr a změnu účtu; - práci s prázdnou databází; - opakované
stažení stejného časového rozsahu; - chybějící data a přerušení
stahování; - převody objemu, marže, SL a TP na demo datech; -
publikování jako single-file EXE.

Nikdy netestuj odesílání skutečných obchodních příkazů bez výslovného
souhlasu uživatele. Nepřepínej automaticky na live účet.

## 13. Doporučený pracovní postup v Copilot Chat

Při zahájení nové práce:

1.  Přečti tento soubor a prozkoumej aktuální projekt.
2.  V režimu Ask nejprve popiš současný stav relevantní části.
3.  Uveď konkrétní soubory, třídy a metody, kterých se změna dotkne.
4.  Odděl zjištěná fakta od předpokladů a otevřených otázek.
5.  Pokud zadání obsahuje nejasné obchodní pravidlo nebo nejednoznačné
    chování, nejprve se zeptej.
6.  Po odsouhlasení implementuj změnu po menších krocích.
7.  Zachovej WinForms Designer kompatibilitu.
8.  Sestav projekt a uveď výsledek, případně přesný seznam chyb a
    warningů.
9.  Shrň změněné soubory a způsob ověření.

### Doporučený první prompt pro analýzu projektu

> Přečti `PROJECT_CONTEXT.md` a prozkoumej celý aktuální projekt Galileo
> Trading. Zatím nic neměň. Zmapuj strukturu projektu, připojení k
> cTrader Open API, OAuth autorizaci, načítání účtu a instrumentů,
> historická data a SQLite, konfiguraci a publikování single-file EXE.
> Zvlášť ověř, zda je skutečně implementováno načítání otevřených pozic,
> nebo zda jde jen o UI. U každé oblasti uveď konkrétní soubory a
> metody, co je hotové a ověřitelné, co je částečné a co chybí.
> Zkontroluj také, zda jsou formuláře editovatelné ve WinForms Designeru
> a zda jsou event handlery připojené v `.Designer.cs`. Na závěr navrhni
> prioritizovaný seznam dalších kroků. Nic neupravuj a nic neodhaduj.

## 14. Finanční diagnostika cTraderu (Etapa 2.2/2.3)

- Export finančních metadat a deal historie se spouští pouze explicitním
  tlačítkem v `BacktestForm`; API požadavky jsou read-only a vyžadují
  aktuálně autorizovaný demo účet.
- Výstup patří do `TestResults/HistoryDiagnostics/<instrument>/<run>-financial-diagnostics/`.
  Metadata jsou snapshot pořízený v `CapturedAtUtc`, nikoli historická sazba
  automaticky platná pro období dealů.
- DealList je omezen na 10 000 záznamů. `hasMore=true` znamená neúplný běh;
  chybějící `hasMore` znamená neověřitelnou úplnost. Duplicitní nebo chybějící
  identifikátory, chybějící čas exekuce a neověřenou vazbu na instrument výstup
  výslovně označuje. Neznámé ID ani finanční hodnoty se nenahrazují nulou.
- `ProtoOAErrorRes`, timeout, zrušení, dosažení limitu a neověřitelná úplnost
  jsou samostatně rozlišované stavy. API error response neobsahuje ID původního
  požadavku, proto je jeho vazba na současně probíhající diagnostický požadavek
  označena jako neověřená.
- Komise ani P/L conversion fee nejsou zahrnuty do backtestu. Aktuální
  `CommissionsIncluded=false` a `PnlConversionFeeIncluded=false`; historické
  finanční náklady se nesmějí dopočítávat z dnešních metadat instrumentu.
- V repozitáři jsou starší adresáře `*-deals` s exportem samotné deal historie;
  nejde o nové společné finanční snapshoty z etapy 2.2. Bez čerstvého explicitního
  exportu z účtu nelze tato data vydávat za ověření aktuálních metadat.

------------------------------------------------------------------------

**Poznámka k aktuálnosti:** Tento dokument zachycuje známý kontext
projektu k 1. 1. 2027. Aktuální zdrojový kód a konfigurace mají vždy
přednost. Pokud se dokument a implementace rozcházejí, nejprve na rozpor
upozorni a neprováděj automatickou migraci ani mazání dat.
