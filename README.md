# Galileo Trading

WinForms aplikace v C# / .NET 10 pro připojení k cTrader Open API, práci s instrumenty a historickými daty, ruční potvrzovaný MARKET obchod a základní poloautomatické sledování signálů. Obchodní příkazy jsou omezeny na demo účet a vyžadují výslovné potvrzení uživatele.

## Co je v této verzi

- Jedna záložka **Konfigurace**.
- Zadání Client ID a Client Secret.
- OAuth přihlášení přes výchozí webový prohlížeč a lokální callback na počítači.
- Připojení k demo Open API serveru.
- Výběr prvního dostupného demo obchodního účtu autorizovaného pro aplikaci.
- Načtení seznamu aktivních instrumentů.
- Načtení M1 historie pro sledované oblíbené instrumenty od nastaveného data a její uložení do SQLite (`galileotrading.db`) pro simulaci a optimalizaci.
- Konfigurace i SQLite databáze používají společné umístění vedle spuštěného EXE, pokud je zapisovatelné; jinak `%LOCALAPPDATA%\GalileoTrading`. Při fallbacku se existující konfigurace a databáze bezpečně kopírují a původní soubory zůstávají zachovány.
- SQLite schéma se inicializuje před zobrazením hlavního okna, je verzované pomocí `PRAGMA user_version` a při migraci existující databáze se předem vytváří ověřená záloha.
- Client Secret a refresh token jsou chráněny Windows DPAPI pro aktuálního uživatele Windows.
- Formulář `MainForm` je rozdělen do `MainForm.cs` a `MainForm.Designer.cs`. Ovládací prvky a události jsou deklarovány standardním způsobem pro WinForms Designer.

## 1. Redirect URI – bez veřejné IP

Pro desktopovou aplikaci není potřeba veřejná IP adresa ani veřejný webový server. Aplikace na počítači krátce otevře lokální port a browser po autorizaci přesměruje zpět na loopback adresu.

V nastavení Open API aplikace přidej přesně toto Redirect URI:

```text
http://127.0.0.1:43821/
```

Stejná hodnota musí být v poli Redirect URI v Galileo Trading. Pokud už je v portálu jiné URI, můžeš přidat další; není nutné to původní mazat.

Při kliknutí na **Přihlásit k cTrader** se otevře prohlížeč. Pro čtení účtu stačí scope `accounts`; ruční demo MARKET příkaz vyžaduje scope `trading` a účetní právo `FULL_ACCESS`. Po změně scope použij **Nová autorizace**.

Port 43821 musí být volný. Pokud by jej používala jiná aplikace, změň port v Redirect URI v portálu i v aplikaci.

## 2. Předpoklady

- Visual Studio 2026 s workloadem **.NET desktop development**.
- .NET 10 SDK.
- Přístup k NuGet.org pro obnovení balíčků.
- Schválená Open API aplikace (stav v portálu musí umožnit autorizaci).
- cTrader demo obchodní účet u Pepperstone propojený se stejným cTrader ID a autorizovaný pro tuto Open API aplikaci.

Použité balíčky:

- `cTrader.OpenAPI.Net` 1.4.4
- `Microsoft.Data.Sqlite` 11.0.1
- `System.Security.Cryptography.ProtectedData` 11.0.1

## 3. Sestavení ve Visual Studiu

1. Otevři `GalileoTrading.sln`.
2. Nech obnovit NuGet balíčky.
3. Zvol konfiguraci Release a platformu x64 (nebo Any CPU; publish RID je nastaven ve `.csproj`).
4. Sestav projekt.

Pro vytvoření jednoho samostatného EXE spusť v adresáři řešení:

```powershell
dotnet publish .\GalileoTrading\GalileoTrading.csproj -c Release -r win-x64 --self-contained true
```

Výstup bude v:

```text
GalileoTrading\bin\Release\net10.0-windows\win-x64\publish\GalileoTrading.exe
```

## 4. První spuštění

1. Spusť EXE z uživatelsky zapisovatelné složky, například `C:\Petr\Tools\GalileoTrading\` (ne z `Program Files`).
2. Vyplň Client ID a Client Secret.
3. Zkontroluj Redirect URI `http://127.0.0.1:43821/`.
4. Klikni **Uložit nastavení**.
5. Klikni **Přihlásit k cTrader** a dokonči autorizaci v prohlížeči.
6. V Oblíbených označ instrumenty jako Sledovat a v Konfiguraci klikni **Dočíst sledovanou historii**.

Pokud se přihlašuješ poprvé, aplikace získá a uloží refresh token. Při dalším spuštění použije refresh token automaticky. Tlačítko **Nová autorizace** vynutí nové přihlášení přes browser.

## 5. Umístění dat aplikace

- `galileotrading.json` – Client ID, Redirect URI a DPAPI zašifrovaný Client Secret/refresh token.
- `galileotrading.db` – SQLite databáze historických svíček.
- Oba soubory jsou ve stejném adresáři: vedle skutečně spuštěného EXE, pokud je zapisovatelný, jinak v `%LOCALAPPDATA%\GalileoTrading`. Umístění se určí centrálně a funguje i pro single-file EXE bez použití dočasné extrakční složky.
- Pokud fallback vyžaduje přesun existující databáze, SQLite vytvoří konzistentní kopii, ověří integritu a dostupnost kopie a teprve poté ji aplikace použije. Původní databáze se nemaže. Konfigurace se kopíruje atomicky a původní soubor zůstává zachován.
- Databáze používá `PRAGMA user_version` (aktuální schéma verze 1). Inicializace a případná migrace proběhnou před spuštěním hlavního okna; před migrací existující databáze vznikne ověřená záloha.

DPAPI ochrana znamená, že uložená tajemství lze rozšifrovat pod stejným účtem Windows na stejném počítači. Při přesunu konfigurace na jiný počítač nebo jiný Windows účet nebude možné tajemství rozšifrovat; bude nutná nová autorizace.

## 6. Omezení a známé vlastnosti první verze

- Záměrně pouze demo server; live server není použit.
- Ruční demo MARKET BUY/SELL je dostupný z oblíbených instrumentů. Před odesláním vyžaduje čerstvou kotaci, úplná objemová metadata min/max/krok, Stop Loss a explicitní potvrzení.
- **Sledovat obchody** spustí základní M1 signálový monitor pouze při zapnutém Globálním povolení, Auto a Schvalovat pro instrument; samotné Auto ani přihlášení po startu aplikace monitor nespouští. Monitor využívá spot stream cTraderu, vyhodnocuje dokončené M1 svíčky, zobrazuje živý náhled BUY i SELL a u každého nového vstupního signálu čeká na výslovné potvrzení; odmítnutí pokračuje ve sledování. Příkazy zůstávají demo-only.
- Počet souběžných pozic se omezuje podle nastavení strategie. Monitor i simulace převádějí cílovou marži na šarži pomocí cTrader odhadu BUY/SELL v mezích min/max/kroku; simulace a optimalizace používají pouze objemy zarovnané na krok a v záhlaví ukazují odhadnutou marži i loty.
- Oblíbené, instrumenty, otevřené obchody a tabulky simulace uchovávají dostupné rozložení sloupců; výšky záhlaví a rozměry/pozice/maximalizace hlavního okna se ukládají do konfigurace. Dialog strategie i simulace lze zavřít klávesou Esc. Záložka Otevřené obchody načítá živé pozice po přihlášení a ručně; aktuální cena se aktualizuje spot streamem. API v tomto SDK neposkytuje přímé P/L pozic, proto se neodhaduje.
- Návrhové SL/TP v monitoru jsou pouze orientační odhad odvozený z marže a efektivní páky; nezaručují skutečnou peněžní ztrátu/zisk podle specifikace instrumentu. Automatické uzavírání pozic není součástí tohoto základu.
- Historie se načítá v M1 pro oblíbené instrumenty označené Sledovat, od nastaveného data nebo poslední uložené svíčky. Svíčky v UTC zůstávají v SQLite pro simulaci; samostatná XAUUSD tabulka byla z konfigurace odstraněna.
- API poskytuje OHLC trend bary, nikoliv skutečný tick-by-tick průběh. Tick volume je počet ticků v dané svíčce, nikoliv burzovní objem.
- Přesnost zpětné simulace SL/TP z M1 svíček bude omezená: pokud se SL i TP vejdou do rozsahu jedné svíčky, z OHLC samotného nelze určit, která úroveň byla dosažena první.
- Záložka Účet načítá balance, použitou marži, měnu účtu, bonusy, páku a další základní údaje. SDK 1.4.4 neexponuje direktní zprávy equity/free margin/margin level/unrealizovaný P/L; tyto hodnoty nejsou zobrazovány jako nula.
- Záložka Otevřené obchody zobrazuje pozice vrácené reconcile API včetně vstupních a ochranných cen, použitou marži a aktuální kotaci. Aktuální zisk/ztráta pozice není SDK 1.4.4 přímo dostupná, proto ji aplikace neprezentuje jako vypočtenou hodnotu.

## Oficiální dokumentace

- https://help.ctrader.com/open-api/
- https://help.ctrader.com/open-api/account-authentication/
- https://help.ctrader.com/open-api/symbol-data/
- https://help.ctrader.com/open-api/net_SDK/net-sdk-index/


## Verze rozšířená o hlavní záložky

- Instrumenty: katalog ID a kódů/názvů instrumentů z cTraderu, rychlé filtrování a přidání do oblíbených.
- Oblíbené: filtrováno pouze oblíbené instrumenty, min/max/krok šarže, Sledovat/Auto/Schvalovat, parametry strategie, ruční demo MARKET obchod a okno poloautomatického sledování signálů.
- Účet: načtení základních finančních údajů z `ProtoOATraderRes`, `ProtoOAReconcileRes` a `ProtoOAAssetListRes`; ruční tlačítko Refresh.
- Otevřené obchody: živé pozice se načítají po přihlášení nebo tlačítkem Obnovit; aktuální kotace se průběžně obnovuje přes spot stream. Správa ani automatické uzavírání pozic zatím nejsou součástí aplikace.
- Konfigurace: OAuth údaje a načtení historických M1 dat.

Konfigurace a databáze se ukládají vedle skutečně spuštěného EXE, pokud je složka zapisovatelná. Při instalaci do chráněné složky (např. Program Files) se oba soubory ukládají do `%LOCALAPPDATA%\GalileoTrading`; existující data se bezpečně kopírují a původní soubory zůstávají zachovány. To funguje i při publikování jako single-file EXE.
