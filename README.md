# Trading Helper

Programa d'escriptori en C# (.NET 10 i Avalonia) per contrastar idees d'accions i descobrir-ne de pròpies.

- **Idees**: enganxa missatges del Discord; el programa troba les accions, mira com han anat des de l'endemà i ho compara amb l'índex. També resumeix qui encerta més. Cada idea pot portar la seva gràfica i un pla (entrada, stop i objectiu) que el programa segueix dia a dia.
- **Empresa**: nou comprovacions explicades (creixement, deute, valoració…) i cinc estratègies provades amb fins a deu anys de preus.
- **Descobrir**: aplica les mateixes comprovacions a tot un sector del S&P 500 o a empreses espanyoles grans.

## Executar des del codi

    dotnet run --project src/App
    dotnet test

## Crear l'executable per a Windows

    dotnet publish src/App -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=none -o publicat

## Coses a saber

- Els preus i comptes surten de Yahoo Finance, que no és una API oficial i pot canviar o limitar peticions. Tot l'accés és a `src/Core/YahooData.cs`.
- Les idees es desen a `%LocalAppData%\TradingHelper\idees.json` i les gràfiques a la subcarpeta `grafiques`, només al teu ordinador.
- InvestingPro: el Fair Value i la nota de salut s'apunten a mà (pestanya Empresa) i es desen a `investing.json`. El programa no llegeix res del web d'Investing.com, que no permet extreure'n dades automàticament.
- Seguiment dels plans: si un mateix dia es toquen l'stop i l'objectiu, compta l'stop. El dia del missatge no compta.
- L'índex de comparació és l'ETF SPY (S&P 500) per a accions dels EUA i EXSA.DE (STOXX Europe 600) per a símbols amb borsa, com SAN.MC. No es converteixen divises.
- La llista del S&P 500 ve de github.com/datasets/s-and-p-500-companies. Només inclou les empreses que hi són avui, i això fa que el passat sembli millor del que va ser.
- No és assessorament financer.
