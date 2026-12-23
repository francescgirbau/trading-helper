# Trading Helper

Programa en C# (.NET 10 i Avalonia) per a Windows i Android per contrastar idees d'accions i descobrir-ne de pròpies.

- **Idees**: enganxa missatges del Discord; el programa troba les accions, mira com han anat des de l'endemà i ho compara amb l'índex. També resumeix qui encerta més. Cada idea pot portar la seva gràfica i un pla (entrada, stop i objectiu) que el programa segueix dia a dia.
- **Empresa**: nou comprovacions explicades (creixement, deute, valoració…) i cinc estratègies provades amb fins a deu anys de preus.
- **Descobrir**: aplica les mateixes comprovacions a tot un sector del S&P 500 o a empreses espanyoles grans.

## Carpetes

- `src/Core`: càlculs i dades. `src/Ui`: pantalles compartides. `src/App`: Windows. `src/Android`: Android. `src/Worker`: servidor de sincronització.

## Executar des del codi

    dotnet run --project src/App
    dotnet test

## Crear l'executable per a Windows

    dotnet publish src/App -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=none -o publicat

## Crear l'APK per a Android

Cal `dotnet workload install android`, un JDK 21 i l'SDK d'Android (plataforma 36). Aquest projecte no és a `TradingHelper.slnx` perquè el programa de Windows es pugui compilar sense tot això.

    dotnet publish src/Android -c Release

Abans de cada versió nova, puja `ApplicationVersion` a `src/Android/Android.csproj`. Signa-la sempre amb la mateixa clau (no és al repositori): si canvia, Android obliga a desinstal·lar l'anterior i es perden les dades del telèfon.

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

## Coses a saber

- Els preus i comptes surten de Yahoo Finance, que no és una API oficial i pot canviar o limitar peticions. Tot l'accés és a `src/Core/YahooData.cs`.
- Les idees es desen a `%LocalAppData%\TradingHelper\idees.json` i les gràfiques a la subcarpeta `grafiques`, només al teu ordinador.
- InvestingPro: el Fair Value i la nota de salut s'apunten a mà (pestanya Empresa) i es desen a `investing.json`. El programa no llegeix res del web d'Investing.com, que no permet extreure'n dades automàticament.
- Seguiment dels plans: si un mateix dia es toquen l'stop i l'objectiu, compta l'stop. El dia del missatge no compta.
- L'índex de comparació és l'ETF SPY (S&P 500) per a accions dels EUA i EXSA.DE (STOXX Europe 600) per a símbols amb borsa, com SAN.MC. No es converteixen divises.
- La llista del S&P 500 ve de github.com/datasets/s-and-p-500-companies. Només inclou les empreses que hi són avui, i això fa que el passat sembli millor del que va ser.
- No és assessorament financer.
