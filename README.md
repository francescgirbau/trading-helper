# Trading Helper

Programa en C# (.NET 10 i Avalonia) per a Windows i Android per contrastar idees d'accions i descobrir-ne de pròpies.

- **Mercat** (pantalla d'inici): com han anat els índexs i els 11 sectors del S&P 500 en una sessió, una setmana, un mes i un any, amb la tendència dibuixada. Clicar un sector en busca les empreses a «Descobrir».
- **Idees**: enganxa missatges del Discord; el programa troba les accions, mira com han anat des de l'endemà i ho compara amb l'índex. També resumeix qui encerta més. Cada idea pot portar la seva gràfica i un pla (entrada, stop i objectiu) que el programa segueix dia a dia. Les idees «A vigilar» no diuen si pujarà o baixarà: tenen un nivell i el programa avisa quan el preu el passa. Clicar una idea obre l'anàlisi de l'empresa, i «Edita» permet canviar-la, també la data. Si una acció perd força (el preu i l'EMA 21 passen per sota de l'EMA 50), el programa ho diu i pots deixar de seguir-la: no s'esborra ni deixa de comptar per a l'autor, però ja no avisa. Clicar una gràfica l'amplia.
- **En espera**: accions que criden l'atenció però en què encara no és el moment d'entrar, amb una nota de per què. No avisen, no compten als resultats ni surten a l'anàlisi setmanal. Quan arriba el moment, «Passa a «Idees»» les comença a seguir amb la data d'aquell dia.
- **Empresa**: veles japoneses amb volum, mitjanes, suports i resistències, les idees desades sobre l'empresa amb la seva gràfica, nou comprovacions explicades (creixement, deute, valoració…) i sis estratègies provades amb fins a deu anys de preus. També hi ha la prova de ruptures: què va passar cada vegada que l'acció va trencar una resistència, sola o amb totes les accions desades a «Idees».
- **Quant comprar** (dins d'«Empresa»): amb el preu d'entrada, el de sortida i els diners que estàs disposat a perdre, diu quantes accions comprar, quants diners cal posar-hi i quant perdries.
- **Descobrir**: aplica les mateixes comprovacions a tot un sector del S&P 500 o a empreses espanyoles grans. També filtra per senyals del preu: a prop del màxim o del mínim de l'any, volum inusual o RSI extrem.

## Carpetes

- `src/Core`: càlculs i dades. `src/Ui`: pantalles compartides. `src/App`: Windows. `src/Android`: Android. `src/Worker`: servidor de sincronització.

## Executar des del codi

    dotnet run --project src/App
    dotnet test

## Versions i actualitzacions

Cada canvi que arriba a `main` publica una versió nova a [Releases](https://github.com/francescgirbau/trading-helper/releases) (`.github/workflows/publica.yml`). Els programes instal·lats la detecten en obrir-se, i cada 6 hores si queden oberts, i ofereixen instal·lar-la.

- **Windows:** `TradingHelper-Instalador.exe`, fet amb [Velopack](https://velopack.io). S'instal·la a `%LocalAppData%\TradingHelper.App`, a part de les idees. No està signat i Windows avisa que no en coneix l'editor.
- **Android:** `TradingHelper.apk`. El botó «Instal·la-la» obre la descàrrega al navegador i la persona obre el fitxer. El programa no la instal·la sol perquè caldria el permís `REQUEST_INSTALL_PACKAGES`, i Play Protect va bloquejar la 0.5.2, que el demanava.

El flux necessita dos secrets del repositori: `ANDROID_KEYSTORE_BASE64` i `ANDROID_KEYSTORE_PASSWORD`. La clau ha de ser sempre la mateixa: si canvia, Android obliga a desinstal·lar el programa i es perden les dades del telèfon que no estiguin sincronitzades.

Per compilar l'APK a mà cal `dotnet workload install android`, un JDK 21 i l'SDK d'Android (plataforma 36). Aquest projecte no és a `TradingHelper.slnx` perquè el programa de Windows es pugui compilar sense tot això.

    dotnet publish src/Android -c Release

## Sincronització

El servidor és un Worker de Cloudflare amb una base de dades D1 (`src/Worker`), dins del pla gratuït. El programa hi parla en obrir-se, en desar canvis i en prémer «Actualitza». Els preus els demana cada aparell directament.

Ja està desplegat. Per publicar canvis del servidor:

    cd src/Worker
    npx wrangler deploy

Per muntar-lo de zero en un altre compte:

    npx wrangler d1 create trading-helper        # copia el database_id a wrangler.toml
    npx wrangler d1 execute trading-helper --remote --file schema.sql
    npx wrangler deploy
    npx wrangler secret put SYNC_TOKEN           # un secret aleatori llarg

El codi que s'enganxa a cada aparell és `TH1.` seguit de l'adreça del Worker, un salt de línia i el secret, tot en Base64. De cada idea guanya l'últim canvi.

### Lectura per a l'anàlisi setmanal

`GET /ideas` retorna, de cada idea que encara se segueix (sense `StoppedOn`), l'acció, la data, el sentit i els preus (entrada o nivell, stop i objectiu). No inclou els textos, els autors, les gràfiques ni les notes. Fa servir un altre secret, `READ_TOKEN`, que no serveix per sincronitzar ni per canviar res. Sense aquest secret, l'accés està tancat:

    npx wrangler secret put READ_TOKEN           # un secret aleatori llarg, diferent de SYNC_TOKEN

## Coses a saber

- Els preus i comptes surten de Yahoo Finance, que no és una API oficial i pot canviar o limitar peticions. Tot l'accés és a `src/Core/YahooData.cs`.
- Els preus es desen a la carpeta `cache` de cada aparell. Amb la borsa tancada no es tornen a demanar i, amb la borsa oberta, com a molt un cop per hora i només l'últim mes. Es baixa tota la història si hi ha hagut un dividend o un split, si falten dies o un cop al mes. Els comptes es guarden 3 dies. Sense connexió es fa servir el que hi ha desat, i el programa ho diu.
- Idees per vigilar: compta el preu de tancament, no si el toca durant el dia. A Windows només ho mira quan és obert o es prem «Actualitza».
- Avisos amb el programa tancat (només Android, `src/Android/LevelJob.cs`): el telèfon mira cada hora, aproximadament, si alguna idea «A vigilar» ha tancat a l'altra banda del nivell i envia una notificació sense so. No compta la sessió en curs, i cada avís arriba una sola vegada. L'hora la decideix Android per estalviar bateria, i pot trigar hores si el telèfon no es fa servir. Permisos: notificacions (el demana quan hi ha un nivell per vigilar), estat de la xarxa i arrencada del telèfon.
- Moviment inusual (`src/Core/DayMove.cs`): l'última sessió s'ha mogut almenys 3 vegades el que es mou de mitjana en un dia, segons les 14 sessions anteriors. Amb la borsa oberta compta el que s'ha mogut fins ara. No diu si és bo o dolent, ni cap a on anirà el preu.
- Les idees es desen a `%LocalAppData%\TradingHelper\idees.json` i les gràfiques a la subcarpeta `grafiques`, només al teu ordinador.
- InvestingPro: el Fair Value i la nota de salut s'apunten a mà (pestanya Empresa) i es desen a `investing.json`. El programa no llegeix res del web d'Investing.com, que no permet extreure'n dades automàticament.
- Seguiment dels plans: si un mateix dia es toquen l'stop i l'objectiu, compta l'stop. El dia del missatge no compta.
- «Quant comprar» (`src/Core/PositionSize.cs`): la pèrdua màxima es demana en euros i es converteix amb l'últim canvi de Yahoo. S'arrodoneix cap avall a accions senceres. Només serveix per comprar, no per a idees baixistes, i no inclou comissions ni impostos. Si l'empresa té un pla alcista actiu amb stop, agafa els preus del pla. La pèrdua màxima no es desa en tancar el programa.
- «En espera»: és una idea amb `OnHold`, i sempre porta també `StoppedOn`, perquè ni les versions antigues del programa ni `GET /ideas` la segueixin. Passar-hi una idea que ja es seguia n'apunta una còpia i deixa l'original com a «ja no la segueixes», que segueix comptant per a l'autor. En tornar a «Idees», la idea passa a ser de «Jo».
- Suports i resistències (`src/Core/PriceLevels.cs`): zones on el preu ha girat almenys dues vegades l'últim any. Un gir és un màxim o mínim respecte de les 5 sessions de cada costat, i per això els més recents triguen 5 sessions a comptar.
- Prova de ruptures (`src/Core/Breakouts.cs`): una ruptura és un tancament per sobre d'una resistència que ja es coneixia el dia abans, i té molt volum si és almenys 1,5 vegades la mitjana de 50 sessions. Es compra al tancament de l'endemà i es ven al cap de 63 sessions, amb un cost del 0,1 % per operació. Es compara amb comprar un dia qualsevol i amb comprar i mantenir. Amb menys de 20 casos, o si la diferència pot ser sort, el programa ho diu. Els valors no s'han ajustat perquè surti millor.
- L'índex de comparació és l'ETF SPY (S&P 500) per a accions dels EUA i EXSA.DE (STOXX Europe 600) per a símbols amb borsa, com SAN.MC. No es converteixen divises.
- Mercat i «Puja l'acció o puja tot?» (`src/Core/Market.cs`): cada sector és el seu ETF Select Sector SPDR (XLK, XLE…). Una acció es compara amb el seu sector només si és al S&P 500; si no, només amb l'índex. Per sota de 3 punts de diferència en un mes, el programa diu que s'han mogut igual; és un criteri nostre.
- «Dades clau» i senyals (`src/Core/KeyFigures.cs`): es calculen amb els preus i els comptes de Yahoo, no surten de Finviz. El valor a la borsa fa servir les accions diluïdes de l'últim exercici i és aproximat.
- La llista del S&P 500 ve de github.com/datasets/s-and-p-500-companies. Només inclou les empreses que hi són avui, i això fa que el passat sembli millor del que va ser.
- No és assessorament financer.
