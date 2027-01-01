using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Reactive.Linq;
using System.Reactive.Threading.Tasks;
using System.Text;
using System.Text.Json;
using OpenAPI.Net;
using GalileoTrading.Models;

namespace GalileoTrading.Services;

public sealed class CTraderApi : IDisposable
{
    private const string DemoHost = "demo.ctraderapi.com";
    private const int ApiPort = 5035;
    private readonly HttpClient _http = new();
    private readonly SemaphoreSlim _connectionGate = new(1, 1);
    private OpenClient? _client;
    private IDisposable? _clientErrorSubscription;
    private volatile Exception? _connectionError;
    private string _clientId = "";
    private string _clientSecret = "";
    private string _redirectUri = "";
    private Action<string>? _connectionLog;
    private long _accountId;
    private decimal _accountLeverage;
    private readonly Dictionary<long, ProtoOASymbol> _symbolDetailsById = new();
    private readonly Dictionary<long, InstrumentLeverageProfile> _leverageProfileBySymbol = new();
    private readonly Dictionary<long, ProtoOAAsset> _assetsById = new();
    private readonly Dictionary<long, (long BaseAssetId, long QuoteAssetId)> _symbolAssetIdsById = new();
    private string _accountCurrency = "";
    private readonly SemaphoreSlim _orderGate = new(1, 1);
    private readonly SemaphoreSlim _accountSnapshotGate = new(1, 1);
    private string _accessToken = "";

    public long AccountId => _accountId;
    public bool IsDemoAccount { get; private set; }
    public bool HasTradingScope { get; private set; }
    public bool HasAccountTradingRights { get; private set; }
    public string AccountDescription { get; private set; } = "";
    public IReadOnlyList<InstrumentCatalogItem> Symbols { get; private set; } = [];
    public string AccountCurrency => _accountCurrency;
    public string AccountBrokerName { get; private set; } = "";
    public bool IsConnected => _client is { IsDisposed: false } && _accountId != 0 && _connectionError is null;
    public event Action<Exception>? ConnectionLost;
    public event Action? ConnectionRestored;
    public event Action<PositionPnlApiTiming>? PositionPnlApiRequestCompleted;

    public async Task ConnectAsync(string clientId, string clientSecret, string redirectUri, string? refreshToken, Action<string> log, bool forceOAuth = false)
    {
        if (string.IsNullOrWhiteSpace(clientId) || string.IsNullOrWhiteSpace(clientSecret))
            throw new InvalidOperationException("Vyplň Client ID a Client Secret.");

        _clientId = clientId;
        _clientSecret = clientSecret;
        _redirectUri = redirectUri;
        _connectionLog = log;
        TokenResponse token;
        if (!forceOAuth && !string.IsNullOrWhiteSpace(refreshToken))
        {
            log("Obnovuji přístupový token...");
            token = await RefreshTokenAsync(clientId, clientSecret, refreshToken);
        }
        else
        {
            log("Otevírám přihlášení cTrader ID v prohlížeči...");
            string code = await GetAuthorizationCodeAsync(clientId, redirectUri);
            log("Autorizace potvrzena, získávám token...");
            token = await ExchangeCodeAsync(clientId, clientSecret, redirectUri, code);
        }

        _accessToken = token.AccessToken;
        if (string.IsNullOrWhiteSpace(token.RefreshToken))
            throw new InvalidOperationException("cTrader nevrátil refresh token.");

        _clientErrorSubscription?.Dispose();
        _clientErrorSubscription = null;
        _client?.Dispose();
        _connectionError = null;
        _accountId = 0;
        IsDemoAccount = false;
        HasTradingScope = false;
        HasAccountTradingRights = false;
        AccountDescription = "";
        AccountBrokerName = "";
        _symbolDetailsById.Clear();
        _leverageProfileBySymbol.Clear();
        _assetsById.Clear();
        _symbolAssetIdsById.Clear();
        _accountCurrency = "";
        _client = new OpenClient(DemoHost, ApiPort, TimeSpan.FromSeconds(10), 40);
        var client = _client;
        _clientErrorSubscription = client.Subscribe(_ => { }, exception => HandleClientError(client, exception));
        log("Připojuji se k demo serveru cTrader...");
        await _client.Connect();

        var appAuthTask = _client.OfType<ProtoOAApplicationAuthRes>().FirstAsync().ToTask();
        await _client.SendMessage(new ProtoOAApplicationAuthReq
        {
            ClientId = clientId,
            ClientSecret = clientSecret
        }, ProtoOAPayloadType.ProtoOaApplicationAuthReq);
        await appAuthTask.WaitAsync(TimeSpan.FromSeconds(20));
        log("Open API aplikace autorizována.");

        var accountsTask = _client.OfType<ProtoOAGetAccountListByAccessTokenRes>().FirstAsync().ToTask();
        await _client.SendMessage(new ProtoOAGetAccountListByAccessTokenReq { AccessToken = _accessToken },
            ProtoOAPayloadType.ProtoOaGetAccountsByAccessTokenReq);
        var accounts = await accountsTask.WaitAsync(TimeSpan.FromSeconds(20));
        HasTradingScope = accounts.HasPermissionScope && accounts.PermissionScope == ProtoOAClientPermissionScope.ScopeTrade;
        log(HasTradingScope
            ? "OAuth oprávnění: SCOPE_TRADE (příkazy jsou povoleny podle práv účtu)."
            : $"OAuth oprávnění: {(accounts.HasPermissionScope ? accounts.PermissionScope.ToString() : "neznámé")}; nové obchodní příkazy nebudou povoleny.");
        var demoAccount = accounts.CtidTraderAccount.FirstOrDefault(a => !a.IsLive);
        if (demoAccount is null)
            throw new InvalidOperationException("Pro toto cTrader ID nebyl nalezen žádný autorizovaný demo obchodní účet. Zkontroluj, zda máš demo účet u Pepperstone a zda jsi jej autorizoval.");

        _accountId = (long)demoAccount.CtidTraderAccountId;
        IsDemoAccount = !demoAccount.IsLive;
        AccountDescription = $"DEMO | login {demoAccount.TraderLogin} | account ID {_accountId}";
        log($"Nalezen demo účet: {AccountDescription}");

        var accountAuthTask = _client.OfType<ProtoOAAccountAuthRes>()
            .Where(x => x.CtidTraderAccountId == _accountId).FirstAsync().ToTask();
        await _client.SendMessage(new ProtoOAAccountAuthReq
        {
            CtidTraderAccountId = _accountId,
            AccessToken = _accessToken
        }, ProtoOAPayloadType.ProtoOaAccountAuthReq);
        await accountAuthTask.WaitAsync(TimeSpan.FromSeconds(20));
        log("Demo obchodní účet autorizován.");

        var symbolsTask = _client.OfType<ProtoOASymbolsListRes>()
            .Where(x => x.CtidTraderAccountId == _accountId).FirstAsync().ToTask();
        await _client.SendMessage(new ProtoOASymbolsListReq
        {
            CtidTraderAccountId = _accountId,
            IncludeArchivedSymbols = false
        }, ProtoOAPayloadType.ProtoOaSymbolsListReq);
        var symbolsResponse = await symbolsTask.WaitAsync(TimeSpan.FromSeconds(30));
        _symbolDetailsById.Clear();
        _symbolAssetIdsById.Clear();
        foreach (var lightSymbol in symbolsResponse.Symbol)
        {
            if (lightSymbol.HasBaseAssetId && lightSymbol.HasQuoteAssetId)
                _symbolAssetIdsById[lightSymbol.SymbolId] = (lightSymbol.BaseAssetId, lightSymbol.QuoteAssetId);
        }
        foreach (var symbolIds in symbolsResponse.Symbol.Select(symbol => symbol.SymbolId).Chunk(100))
        {
            var detailsTask = _client.OfType<ProtoOASymbolByIdRes>()
                .Where(response => response.CtidTraderAccountId == _accountId).FirstAsync().ToTask();
            var detailsRequest = new ProtoOASymbolByIdReq { CtidTraderAccountId = _accountId };
            detailsRequest.SymbolId.AddRange(symbolIds);
            await _client.SendMessage(detailsRequest, ProtoOAPayloadType.ProtoOaSymbolByIdReq);
            var details = await detailsTask.WaitAsync(TimeSpan.FromSeconds(20));
            foreach (var detail in details.Symbol)
                _symbolDetailsById[detail.SymbolId] = detail;
        }

        Symbols = symbolsResponse.Symbol
            .Select(symbol =>
            {
                _symbolDetailsById.TryGetValue(symbol.SymbolId, out var metadata);
                return new InstrumentCatalogItem
                {
                    Id = symbol.SymbolId,
                    Code = symbol.SymbolName,
                    Name = !string.IsNullOrWhiteSpace(symbol.Description) && !string.Equals(symbol.Description, symbol.SymbolName, StringComparison.OrdinalIgnoreCase)
                        ? symbol.Description
                        : symbol.SymbolName,
                    Description = symbol.Description,
                    BaseAssetCode = symbol.HasBaseAssetId && _assetsById.TryGetValue(symbol.BaseAssetId, out var baseAsset)
                        ? GetAssetCode(baseAsset) : "",
                    QuoteAssetCode = symbol.HasQuoteAssetId && _assetsById.TryGetValue(symbol.QuoteAssetId, out var quoteAsset)
                        ? GetAssetCode(quoteAsset) : "",
                    Digits = metadata?.Digits ?? 0,
                    PipPosition = metadata?.HasPipPosition == true ? metadata.PipPosition : null,
                    LotSizeUnits = metadata?.HasLotSize == true
                        ? TradeEconomicsCalculator.GetContractSizePerLot(metadata.LotSize) : 0m,
                    ContractSizePerLot = metadata?.HasLotSize == true && metadata.LotSize > 0
                        ? TradeEconomicsCalculator.GetContractSizePerLot(metadata.LotSize) : null,
                    SwapLong = metadata?.HasSwapLong == true ? (decimal)metadata.SwapLong : null,
                    SwapShort = metadata?.HasSwapShort == true ? (decimal)metadata.SwapShort : null,
                    SwapCalculationType = metadata?.HasSwapCalculationType == true ? metadata.SwapCalculationType.ToString() : "",
                    SwapRollover3Days = metadata?.HasSwapRollover3Days == true && metadata.SwapRollover3Days != ProtoOADayOfWeek.None
                        ? (int)metadata.SwapRollover3Days : null,
                    SwapPeriodHours = metadata?.HasSwapPeriod == true ? metadata.SwapPeriod : null,
                    SwapTimeMinutes = metadata?.HasSwapTime == true ? metadata.SwapTime : null,
                    ChargeSwapAtWeekends = metadata?.HasChargeSwapAtWeekends == true ? metadata.ChargeSwapAtWeekends : null,
                    MinVolume = metadata?.MinVolume ?? 0,
                    MaxVolume = metadata?.HasMaxVolume == true ? metadata.MaxVolume : 0,
                    StepVolume = metadata?.StepVolume ?? 0,
                    LotSize = metadata?.HasLotSize == true
                        ? TradeEconomicsCalculator.GetApiUnitsPerLot(metadata.LotSize) : 0,
                    FinancialMetadata = metadata is null
                        ? null
                        : CTraderFinancialMetadataMapper.MapSymbol(metadata)
                };
            })
            .OrderBy(symbol => symbol.Code, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        log($"Načteno {Symbols.Count} aktivních instrumentů včetně pipových metadat.");
    }

    public async Task EnsureConnectedAsync()
    {
        if (IsConnected)
            return;

        await _connectionGate.WaitAsync();
        try
        {
            if (IsConnected)
                return;
            if (string.IsNullOrWhiteSpace(_clientId) || string.IsNullOrWhiteSpace(_clientSecret) ||
                string.IsNullOrWhiteSpace(_lastRefreshToken) || _connectionLog is null)
                throw new InvalidOperationException("Spojení cTrader Open API není aktivní. Přihlas se znovu přes tlačítko Připojit.", _connectionError);

            await ConnectAsync(_clientId, _clientSecret, _redirectUri, _lastRefreshToken, _connectionLog);
            await LoadAccountSummaryAsync(_connectionLog, includePositionPnl: false);
            ConnectionRestored?.Invoke();
        }
        finally
        {
            _connectionGate.Release();
        }
    }

    private void HandleClientError(OpenClient client, Exception exception)
    {
        if (!ReferenceEquals(_client, client))
            return;

        _connectionError = exception;
        ConnectionLost?.Invoke(exception);
    }

    public async Task<InstrumentLeverageProfile> GetInstrumentLeverageProfileAsync(long symbolId)
    {
        await EnsureConnectedAsync();
        var client = _client!;
        if (_accountLeverage <= 0m)
            throw new InvalidOperationException("cTrader neposkytl platnou páku účtu.");
        if (!_symbolDetailsById.TryGetValue(symbolId, out var symbol))
            throw new InvalidOperationException($"cTrader neposkytl metadata instrumentu ID {symbolId}.");
        if (_leverageProfileBySymbol.TryGetValue(symbolId, out var cachedProfile))
            return cachedProfile;
        if (!symbol.HasLeverageId || symbol.LeverageId <= 0)
        {
            var accountProfile = new InstrumentLeverageProfile(null, _accountLeverage, _accountLeverage, []);
            _leverageProfileBySymbol[symbolId] = accountProfile;
            return accountProfile;
        }

        var leverageTask = client.OfType<ProtoOAGetDynamicLeverageByIDRes>()
            .Where(response => response.CtidTraderAccountId == _accountId).FirstAsync().ToTask();
        await client.SendMessage(new ProtoOAGetDynamicLeverageByIDReq
        {
            CtidTraderAccountId = _accountId,
            LeverageId = symbol.LeverageId
        }, ProtoOAPayloadType.ProtoOaGetDynamicLeverageReq);
        var response = await leverageTask.WaitAsync(TimeSpan.FromSeconds(20));
        var tiers = CTraderFinancialMetadataMapper.MapLeverageTiers(response.Leverage.Tiers);
        var positiveTierLeverages = tiers.Where(tier => tier.RawLeverageCents > 0).ToArray();
        if (positiveTierLeverages.Length == 0)
            throw new InvalidOperationException($"cTrader vrátil neplatný dynamický leverage profil pro {symbolId}.");

        decimal mostConservativeTier = positiveTierLeverages.Min(tier => tier.Leverage);
        decimal effectiveLeverage = Math.Min(_accountLeverage, mostConservativeTier);
        var profile = new InstrumentLeverageProfile(
            symbol.LeverageId, _accountLeverage, effectiveLeverage, Array.AsReadOnly(tiers.ToArray()));
        _leverageProfileBySymbol[symbolId] = profile;
        return profile;
    }

    public async Task<decimal> GetEffectiveLeverageAsync(long symbolId) =>
        (await GetInstrumentLeverageProfileAsync(symbolId)).EffectiveConservativeLeverage;

    public async Task<CTraderInstrumentFinancialMetadataSnapshot> LoadInstrumentFinancialMetadataAsync(
        long expectedAccountId,
        long symbolId,
        string instrumentCode,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        OpenClient? client = _client;
        if (client is null || _accountId == 0 || !IsConnected)
            throw new InvalidOperationException("Nejprve se přihlas k cTraderu.");
        if (!IsDemoAccount || expectedAccountId != _accountId)
            throw new InvalidOperationException("Diagnostika finančních metadat vyžaduje aktuálně autorizovaný demo účet.");
        if (string.IsNullOrWhiteSpace(_accountCurrency))
            throw new InvalidOperationException("Účetní měna demo účtu není načtena; finanční diagnostiku nelze bezpečně označit.");
        if (symbolId <= 0 || !_symbolDetailsById.ContainsKey(symbolId))
            throw new ArgumentOutOfRangeException(nameof(symbolId), "SymbolId nepatří do aktuálně autorizovaného účtu.");

        InstrumentCatalogItem catalogItem = Symbols.FirstOrDefault(symbol => symbol.Id == symbolId)
            ?? throw new InvalidOperationException($"cTrader neposkytl katalogové metadata instrumentu ID {symbolId}.");
        if (!string.Equals(catalogItem.Code, instrumentCode, StringComparison.Ordinal))
            throw new InvalidOperationException("Kód instrumentu neodpovídá aktuálnímu SymbolId.");

        using var symbolRequestCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        using var assetsRequestCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var symbolTask = client.OfType<ProtoOASymbolByIdRes>()
            .Where(response => response.CtidTraderAccountId == expectedAccountId).FirstAsync().ToTask(symbolRequestCancellation.Token);
        var symbolApiErrorTask = CreateAccountApiErrorTask(client, expectedAccountId, symbolRequestCancellation.Token);
        var assetsTask = client.OfType<ProtoOAAssetListRes>()
            .Where(response => response.CtidTraderAccountId == expectedAccountId).FirstAsync().ToTask(assetsRequestCancellation.Token);
        var assetsApiErrorTask = CreateAccountApiErrorTask(client, expectedAccountId, assetsRequestCancellation.Token);
        var symbolRequest = new ProtoOASymbolByIdReq { CtidTraderAccountId = expectedAccountId };
        symbolRequest.SymbolId.Add(symbolId);
        ProtoOASymbolByIdRes symbolResponse;
        ProtoOAAssetListRes assetsResponse;
        try
        {
            await client.SendMessage(symbolRequest, ProtoOAPayloadType.ProtoOaSymbolByIdReq);
            cancellationToken.ThrowIfCancellationRequested();
            await client.SendMessage(new ProtoOAAssetListReq { CtidTraderAccountId = expectedAccountId },
                ProtoOAPayloadType.ProtoOaAssetListReq);

            symbolResponse = await CTraderDealHistoryRequestUtilities.WaitForResponseOrApiErrorAsync(
                symbolTask, symbolApiErrorTask, TimeSpan.FromSeconds(20), symbolRequestCancellation);
            assetsResponse = await CTraderDealHistoryRequestUtilities.WaitForResponseOrApiErrorAsync(
                assetsTask, assetsApiErrorTask, TimeSpan.FromSeconds(20), assetsRequestCancellation);
        }
        finally
        {
            symbolRequestCancellation.Cancel();
            assetsRequestCancellation.Cancel();
        }
        if (symbolResponse.CtidTraderAccountId != expectedAccountId)
            throw new InvalidDataException("cTrader vrátil metadata instrumentu pro jiné ID účtu.");
        ProtoOASymbol symbol = symbolResponse.Symbol.FirstOrDefault(item => item.SymbolId == symbolId)
            ?? throw new InvalidDataException($"cTrader nevrátil požadovaný symbol ID {symbolId}.");

        if (assetsResponse.CtidTraderAccountId != expectedAccountId)
            throw new InvalidDataException("cTrader vrátil metadata aktiv pro jiné ID účtu.");
        var assetsById = new Dictionary<long, ProtoOAAsset>();
        foreach (ProtoOAAsset asset in assetsResponse.Asset)
            assetsById.TryAdd(asset.AssetId, asset);
        long? baseAssetId = _symbolAssetIdsById.TryGetValue(symbolId, out var catalogAssetIds)
            ? catalogAssetIds.BaseAssetId : null;
        long? quoteAssetId = _symbolAssetIdsById.TryGetValue(symbolId, out catalogAssetIds)
            ? catalogAssetIds.QuoteAssetId : null;

        return CTraderFinancialDiagnosticsMapper.MapInstrumentMetadata(
            expectedAccountId,
            _accountCurrency,
            catalogItem.Code,
            catalogItem.Name,
            symbol,
            baseAssetId,
            quoteAssetId,
            baseAssetId.HasValue && assetsById.TryGetValue(baseAssetId.Value, out ProtoOAAsset? baseAsset) ? baseAsset : null,
            quoteAssetId.HasValue && assetsById.TryGetValue(quoteAssetId.Value, out ProtoOAAsset? quoteAsset) ? quoteAsset : null,
            DateTimeOffset.UtcNow);
    }

    public FinancialConditionSnapshotBatch CreateLoadedFinancialConditionSnapshotBatch()
    {
        if (!IsConnected || _accountId <= 0)
            throw new InvalidOperationException("Pro finanční snapshoty musí být připojen autorizovaný cTrader účet.");
        if (string.IsNullOrWhiteSpace(_accountCurrency))
            throw new InvalidOperationException("Účetní měna není načtena; finanční snapshoty nelze označit.");

        DateTimeOffset capturedAtUtc = DateTimeOffset.UtcNow;
        var snapshots = new List<CTraderInstrumentFinancialMetadataSnapshot>(Symbols.Count);
        var errors = new List<string>();
        foreach (InstrumentCatalogItem instrument in Symbols)
        {
            if (!_symbolDetailsById.TryGetValue(instrument.Id, out ProtoOASymbol? symbol))
            {
                errors.Add($"{instrument.Code} (SymbolId {instrument.Id}): cTrader symbol detail není v načteném katalogu.");
                continue;
            }

            long? baseAssetId = null;
            long? quoteAssetId = null;
            if (_symbolAssetIdsById.TryGetValue(instrument.Id, out var assetIds))
            {
                baseAssetId = assetIds.BaseAssetId;
                quoteAssetId = assetIds.QuoteAssetId;
            }

            try
            {
                snapshots.Add(CTraderFinancialDiagnosticsMapper.MapInstrumentMetadata(
                    _accountId,
                    _accountCurrency,
                    instrument.Code,
                    instrument.Name,
                    symbol,
                    baseAssetId,
                    quoteAssetId,
                    baseAssetId.HasValue && _assetsById.TryGetValue(baseAssetId.Value, out ProtoOAAsset? baseAsset)
                        ? baseAsset : null,
                    quoteAssetId.HasValue && _assetsById.TryGetValue(quoteAssetId.Value, out ProtoOAAsset? quoteAsset)
                        ? quoteAsset : null,
                    capturedAtUtc));
            }
            catch (Exception exception) when (exception is ArgumentException or OverflowException or InvalidDataException)
            {
                errors.Add($"{instrument.Code} (SymbolId {instrument.Id}): metadata nelze bezpečně mapovat: {exception.Message}");
            }
        }

        return new FinancialConditionSnapshotBatch
        {
            CapturedAtUtc = capturedAtUtc,
            ExpectedInstrumentCount = Symbols.Count,
            Snapshots = snapshots,
            Errors = errors
        };
    }

    public async Task<AccountSummary> LoadAccountSummaryAsync(
        Action<string> log,
        CancellationToken cancellationToken = default,
        bool includePositionPnl = true)
    {
        ArgumentNullException.ThrowIfNull(log);
        long gateWaitStartedAt = Stopwatch.GetTimestamp();
        await _accountSnapshotGate.WaitAsync(cancellationToken);
        TimeSpan accountGateWait = Stopwatch.GetElapsedTime(gateWaitStartedAt);
        try
        {
        var client = _client;
        long accountId = _accountId;
        if (client is null || accountId == 0)
            throw new InvalidOperationException("Nejprve se přihlas k cTraderu.");

        using var traderRequestCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var traderTask = client.OfType<ProtoOATraderRes>()
            .Where(x => x.CtidTraderAccountId == accountId).FirstAsync().ToTask(traderRequestCancellation.Token);
        var traderApiErrorTask = CreateAccountApiErrorTask(client, accountId, traderRequestCancellation.Token);
        ProtoOATraderRes traderResponse;
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            await client.SendMessage(new ProtoOATraderReq
            {
                CtidTraderAccountId = accountId
            }, ProtoOAPayloadType.ProtoOaTraderReq);
            traderResponse = await CTraderDealHistoryRequestUtilities.WaitForResponseOrApiErrorAsync(
                traderTask, traderApiErrorTask, TimeSpan.FromSeconds(20), traderRequestCancellation);
        }
        finally
        {
            traderRequestCancellation.Cancel();
        }
        if (traderResponse.CtidTraderAccountId != accountId)
            throw new InvalidDataException("cTrader vrátil údaje obchodníka pro jiné ID účtu.");

        var reconcileResponse = await LoadReconcileAsync(cancellationToken);

        using var assetsRequestCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var assetsTask = client.OfType<ProtoOAAssetListRes>()
            .Where(x => x.CtidTraderAccountId == accountId).FirstAsync().ToTask(assetsRequestCancellation.Token);
        var assetsApiErrorTask = CreateAccountApiErrorTask(client, accountId, assetsRequestCancellation.Token);
        ProtoOAAssetListRes assetsResponse;
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            await client.SendMessage(new ProtoOAAssetListReq
            {
                CtidTraderAccountId = accountId
            }, ProtoOAPayloadType.ProtoOaAssetListReq);
            assetsResponse = await CTraderDealHistoryRequestUtilities.WaitForResponseOrApiErrorAsync(
                assetsTask, assetsApiErrorTask, TimeSpan.FromSeconds(20), assetsRequestCancellation);
        }
        finally
        {
            assetsRequestCancellation.Cancel();
        }
        if (assetsResponse.CtidTraderAccountId != accountId)
            throw new InvalidDataException("cTrader vrátil seznam aktiv pro jiné ID účtu.");

        var trader = traderResponse.Trader;
        AccountBrokerName = trader.BrokerName ?? "";
        HasAccountTradingRights = trader.HasAccessRights && trader.AccessRights == ProtoOAAccessRights.FullAccess;
        log($"Práva demo účtu: {(trader.HasAccessRights ? trader.AccessRights.ToString() : "neznámá")}; nové pozice {(HasAccountTradingRights ? "povoleny" : "zakázány")}.");
        _accountLeverage = trader.LeverageInCents / 100m;
        if (!trader.HasMoneyDigits || trader.MoneyDigits > 28)
            throw new InvalidOperationException("cTrader nevrátil platné MoneyDigits pro Balance; kapitál účtu nelze bezpečně převést.");
        decimal traderScale = Scale(trader.MoneyDigits);
        bool balanceIsAvailable = trader.HasBalance;
        decimal balance = balanceIsAvailable ? trader.Balance * traderScale : 0m;
        decimal managerBonus = trader.ManagerBonus * traderScale;
        decimal ibBonus = trader.IbBonus * traderScale;
        decimal nonWithdrawableBonus = trader.NonWithdrawableBonus * traderScale;

        decimal usedMargin = 0m;
        bool positionMarginsAvailable = true;
        foreach (var position in reconcileResponse.Position)
        {
            OpenPositionUsedMarginMapping positionMargin = OpenPositionUsedMarginMapper.Map(
                position.HasUsedMargin, position.UsedMargin, position.HasMoneyDigits, position.MoneyDigits);
            if (!positionMargin.IsAvailable)
            {
                positionMarginsAvailable = false;
                continue;
            }
            usedMargin += positionMargin.Amount!.Value;
        }
        bool hasPendingOrders = reconcileResponse.Order.Count > 0;
        bool usedMarginIsAvailable = !hasPendingOrders && positionMarginsAvailable;
        string usedMarginSource = hasPendingOrders
            ? "Neúplné: Reconcile obsahuje čekající příkazy; jejich rezervovaná marže není zahrnuta do součtu pozic."
            : positionMarginsAvailable
                ? reconcileResponse.Position.Count == 0
                    ? "Odvozeno: reconcile neobsahuje otevřené pozice ani čekající příkazy; UsedMargin = 0."
                    : "Odvozeno jako součet UsedMargin otevřených pozic z reconcile, přepočtených jejich MoneyDigits; nejde o samostatné account-level pole."
                : "Neúplné: alespoň jedné otevřené pozici chybí platná UsedMargin nebo MoneyDigits.";

        _assetsById.Clear();
        foreach (var asset in assetsResponse.Asset)
            _assetsById.TryAdd(asset.AssetId, asset);

        var depositAsset = trader.HasDepositAssetId
            ? assetsResponse.Asset.FirstOrDefault(a => a.AssetId == trader.DepositAssetId)
            : null;
        string depositCurrency = GetAssetCode(depositAsset);
        _accountCurrency = depositCurrency;
        foreach (var instrument in Symbols)
        {
            if (_symbolDetailsById.TryGetValue(instrument.Id, out var unused) &&
                TryGetSymbolAssetIds(instrument.Id, out long baseAssetId, out long quoteAssetId))
            {
                instrument.BaseAssetCode = _assetsById.TryGetValue(baseAssetId, out var baseAsset)
                    ? GetAssetCode(baseAsset) : "";
                instrument.QuoteAssetCode = _assetsById.TryGetValue(quoteAssetId, out var quoteAsset)
                    ? GetAssetCode(quoteAsset) : "";
            }
        }


        OpenPosition[] openPositions = MapOpenPositions(reconcileResponse);
        PositionUnrealizedPnlMapping unrealizedPnl = includePositionPnl
            ? await LoadPositionUnrealizedPnlAsync(
                accountId, openPositions, log, cancellationToken, "account", accountGateWait)
            : CTraderPositionUnrealizedPnlMapper.Unavailable(
                openPositions, "P/L nebyl součástí tohoto interního obnovení účtu.");

        var summary = new AccountSummary
        {
            AccountId = accountId,
            TraderLogin = trader.TraderLogin,
            Environment = "DEMO",
            BrokerName = trader.BrokerName ?? "",
            DepositCurrency = depositCurrency,
            AccountType = trader.AccountType.ToString(),
            Balance = balance,
            BalanceIsAvailable = balanceIsAvailable,
            Equity = null,
            EquitySource = "",
            UsedMargin = usedMargin,
            UsedMarginIsAvailable = usedMarginIsAvailable,
            UsedMarginSource = usedMarginSource,
            FreeMargin = null,
            FreeMarginIsEstimated = false,
            FreeMarginSource = "",
            MarginLevelPercent = null,
            MarginLevelSource = "",
            GrossUnrealizedPnl = unrealizedPnl.GrossTotal,
            NetUnrealizedPnl = unrealizedPnl.NetTotal,
            UnrealizedPnlIsAvailable = unrealizedPnl.IsAvailable,
            UnrealizedPnlStatus = unrealizedPnl.Status,
            UnrealizedPnlMoneyDigits = unrealizedPnl.MoneyDigits,
            OpenPositionsWithUnrealizedPnl = unrealizedPnl.Positions,
            OpenPositionCount = openPositions.Length,
            MissingUnrealizedPnlPositionCount = unrealizedPnl.MissingPositionCount,
            DuplicateUnrealizedPnlPositionIdCount = unrealizedPnl.DuplicatePositionIdCount,
            UnexpectedUnrealizedPnlPositionIdCount = unrealizedPnl.UnexpectedPositionIdCount,
            ManagerBonus = managerBonus,
            IbBonus = ibBonus,
            NonWithdrawableBonus = nonWithdrawableBonus,
            Leverage = _accountLeverage,
            SwapFree = trader.SwapFree,
            UpdatedAtUtc = DateTimeOffset.UtcNow
        };
        var derivedMetrics = AccountSummaryMetricsCalculator.Calculate(summary);
        summary.Equity = derivedMetrics.Equity;
        summary.EquitySource = derivedMetrics.EquitySource;
        summary.FreeMargin = derivedMetrics.FreeMargin;
        summary.FreeMarginIsEstimated = derivedMetrics.FreeMarginIsEstimated;
        summary.FreeMarginSource = derivedMetrics.FreeMarginSource;
        summary.MarginLevelPercent = derivedMetrics.MarginLevelPercent;
        summary.MarginLevelSource = derivedMetrics.MarginLevelSource;

        log("Aktuální údaje obchodního účtu načteny.");
        return summary;
        }
        finally
        {
            _accountSnapshotGate.Release();
        }
    }

    public async Task<IReadOnlyList<OpenPosition>> LoadOpenPositionsAsync(
        Action<string>? log = null,
        CancellationToken cancellationToken = default)
    {
        long gateWaitStartedAt = Stopwatch.GetTimestamp();
        await _accountSnapshotGate.WaitAsync(cancellationToken);
        TimeSpan accountGateWait = Stopwatch.GetElapsedTime(gateWaitStartedAt);
        try
        {
        var response = await LoadReconcileAsync(cancellationToken);
        OpenPosition[] positions = MapOpenPositions(response);
        Action<string>? writeLog = log ?? _connectionLog;
        PositionUnrealizedPnlMapping unrealizedPnl = await LoadPositionUnrealizedPnlAsync(
            response.CtidTraderAccountId, positions, writeLog, cancellationToken, "positions", accountGateWait);
        return unrealizedPnl.Positions;
        }
        finally
        {
            _accountSnapshotGate.Release();
        }
    }

    public async Task<PositionUnrealizedPnlMapping> LoadOpenPositionUnrealizedPnlAsync(
        IReadOnlyList<OpenPosition> positions,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(positions);
        long gateWaitStartedAt = Stopwatch.GetTimestamp();
        await _accountSnapshotGate.WaitAsync(cancellationToken);
        TimeSpan accountGateWait = Stopwatch.GetElapsedTime(gateWaitStartedAt);
        try
        {
            var client = _client;
            long accountId = _accountId;
            if (client is null || accountId == 0 || !IsConnected)
                throw new InvalidOperationException("Účet cTrader není připojen; nerealizovaný P/L nelze obnovit.");

            PositionUnrealizedPnlMapping mapping = await LoadPositionUnrealizedPnlAsync(
                accountId, positions, log: null, cancellationToken: cancellationToken,
                source: "periodic", accountGateWait: accountGateWait, requestWhenEmpty: true);
            if (accountId != _accountId || !ReferenceEquals(client, _client) || !IsConnected)
                return CTraderPositionUnrealizedPnlMapper.Unavailable(
                    positions, "Účet nebo připojení se během načítání P/L změnilo.");

            return mapping;
        }
        finally
        {
            _accountSnapshotGate.Release();
        }
    }

    private OpenPosition[] MapOpenPositions(ProtoOAReconcileRes response)
    {
        var symbolsById = Symbols.ToDictionary(symbol => symbol.Id, symbol => symbol.Code);
        return response.Position.Select(position =>
        {
            var trade = position.TradeData;
            string symbolCode = symbolsById.TryGetValue(trade.SymbolId, out string? code)
                ? code
                : trade.SymbolId.ToString(CultureInfo.InvariantCulture);
            DateTimeOffset openedAt = trade.HasOpenTimestamp
                ? DateTimeOffset.FromUnixTimeMilliseconds(trade.OpenTimestamp)
                : DateTimeOffset.MinValue;
            OpenPositionUsedMarginMapping usedMargin = OpenPositionUsedMarginMapper.Map(
                position.HasUsedMargin, position.UsedMargin, position.HasMoneyDigits, position.MoneyDigits);
            return new OpenPosition(
                position.PositionId,
                trade.SymbolId,
                symbolCode,
                trade.TradeSide == ProtoOATradeSide.Buy ? "BUY" : "SELL",
                trade.Volume,
                (decimal)position.Price,
                position.HasStopLoss ? (decimal)position.StopLoss : null,
                position.HasTakeProfit ? (decimal)position.TakeProfit : null,
                usedMargin.Amount,
                openedAt)
            {
                UsedMarginIsAvailable = usedMargin.IsAvailable,
                UsedMarginRaw = usedMargin.Raw,
                UsedMarginMoneyDigits = usedMargin.MoneyDigits,
                UsedMarginUnavailableReason = usedMargin.UnavailableReason
            };
        }).ToArray();
    }

    private async Task<PositionUnrealizedPnlMapping> LoadPositionUnrealizedPnlAsync(
        long accountId,
        IReadOnlyList<OpenPosition> positions,
        Action<string>? log,
        CancellationToken cancellationToken,
        string source,
        TimeSpan accountGateWait,
        bool requestWhenEmpty = false)
    {
        if (positions.Count == 0 && !requestWhenEmpty)
            return CTraderPositionUnrealizedPnlMapper.ConfirmedEmpty();

        long requestStartedAt = Stopwatch.GetTimestamp();
        DateTimeOffset requestStartedAtUtc = DateTimeOffset.UtcNow;
        DateTimeOffset? requestSentAtUtc = null;
        DateTimeOffset? responseReceivedAtUtc = null;
        bool isAvailable = false;
        bool wasCancelled = false;
        string failureKind = "";
        try
        {
            var response = await LoadPositionUnrealizedPnlResponseAsync(
                accountId, cancellationToken,
                sentAtUtc => requestSentAtUtc = sentAtUtc,
                receivedAtUtc => responseReceivedAtUtc = receivedAtUtc);
            var mapping = CTraderPositionUnrealizedPnlMapper.Map(accountId, positions, response);
            if (!mapping.IsAvailable)
            {
                failureKind = "incomplete";
                log?.Invoke("Nerealizovaný P/L není dostupný: " + mapping.Status);
            }
            isAvailable = mapping.IsAvailable;
            return mapping;
        }
        catch (OperationCanceledException)
        {
            wasCancelled = true;
            failureKind = "cancelled";
            throw;
        }
        catch (CTraderApiResponseException exception)
        {
            failureKind = "api-error";
            string reason = "cTrader API vrátilo chybu při načítání nerealizovaného P/L: " + exception.Message;
            log?.Invoke(reason);
            return CTraderPositionUnrealizedPnlMapper.Unavailable(positions, reason);
        }
        catch (TimeoutException exception)
        {
            failureKind = "timeout";
            string reason = "Časový limit při načítání nerealizovaného P/L: " + exception.Message;
            log?.Invoke(reason);
            return CTraderPositionUnrealizedPnlMapper.Unavailable(positions, reason);
        }
        catch (InvalidDataException exception)
        {
            failureKind = "invalid-response";
            string reason = "Neúplná nebo neplatná odpověď nerealizovaného P/L: " + exception.Message;
            log?.Invoke(reason);
            return CTraderPositionUnrealizedPnlMapper.Unavailable(positions, reason);
        }
        catch (Google.Protobuf.InvalidProtocolBufferException exception)
        {
            failureKind = "invalid-response";
            string reason = "Neplatná protobuf odpověď nerealizovaného P/L: " + exception.Message;
            log?.Invoke(reason);
            return CTraderPositionUnrealizedPnlMapper.Unavailable(positions, reason);
        }
        finally
        {
            TimeSpan requestDuration = requestSentAtUtc.HasValue && responseReceivedAtUtc.HasValue
                ? responseReceivedAtUtc.Value - requestSentAtUtc.Value
                : Stopwatch.GetElapsedTime(requestStartedAt);
            PositionPnlApiRequestCompleted?.Invoke(new PositionPnlApiTiming(
                source, requestStartedAtUtc, accountGateWait, requestSentAtUtc, responseReceivedAtUtc,
                requestDuration, isAvailable, wasCancelled, failureKind));
        }
    }

    private async Task<CTraderPositionUnrealizedPnlResponse> LoadPositionUnrealizedPnlResponseAsync(
        long accountId,
        CancellationToken cancellationToken,
        Action<DateTimeOffset> requestSent,
        Action<DateTimeOffset> responseReceived)
    {
        var client = _client;
        if (client is null || accountId == 0)
            throw new InvalidOperationException("Nejprve se přihlas k cTraderu.");

        using var requestCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var responseTask = client.OfType<ProtoMessage>()
            .Where(message => message.PayloadType == CTraderPositionUnrealizedPnlProtocol.ResponsePayloadType)
            .FirstAsync().ToTask(requestCancellation.Token);
        var apiErrorTask = CreateAccountApiErrorTask(client, accountId, requestCancellation.Token);
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            requestSent(DateTimeOffset.UtcNow);
            await client.SendMessage(CTraderPositionUnrealizedPnlProtocol.CreateRequest(accountId));
            ProtoMessage response = await CTraderDealHistoryRequestUtilities.WaitForResponseOrApiErrorAsync(
                responseTask, apiErrorTask, TimeSpan.FromSeconds(20), requestCancellation);
            responseReceived(DateTimeOffset.UtcNow);
            return CTraderPositionUnrealizedPnlProtocol.ParseResponse(response);
        }
        finally
        {
            requestCancellation.Cancel();
        }
    }

    public async Task<IReadOnlyList<ExpectedMargin>> GetExpectedMarginsAsync(long symbolId,
        IReadOnlyList<long> volumes)
    {
        await EnsureConnectedAsync();
        var client = _client!;
        if (volumes.Count == 0 || volumes.Any(volume => volume <= 0))
            throw new ArgumentException("Pro odhad marže je třeba zadat kladné objemy.", nameof(volumes));
        if (!_symbolDetailsById.ContainsKey(symbolId))
            throw new InvalidOperationException($"cTrader neposkytl metadata instrumentu ID {symbolId}.");

        var responseTask = client.OfType<ProtoOAExpectedMarginRes>()
            .Where(response => response.CtidTraderAccountId == _accountId).FirstAsync().ToTask();
        var request = new ProtoOAExpectedMarginReq { CtidTraderAccountId = _accountId, SymbolId = symbolId };
        request.Volume.AddRange(volumes.Distinct());
        await client.SendMessage(request, ProtoOAPayloadType.ProtoOaExpectedMarginReq);
        var response = await responseTask.WaitAsync(TimeSpan.FromSeconds(20));
        if (!response.HasMoneyDigits)
            throw new InvalidOperationException("cTrader nevrátil MoneyDigits pro odhad marže; její jednotky nelze bezpečně převést.");
        return response.Margin.Select(margin =>
            ExpectedMargin.FromProtocol(margin.Volume, margin.BuyMargin, margin.SellMargin, response.MoneyDigits))
            .ToArray();
    }

    private async Task<ProtoOAReconcileRes> LoadReconcileAsync(CancellationToken cancellationToken = default)
    {
        var client = _client;
        if (client is null || _accountId == 0)
            throw new InvalidOperationException("Nejprve se přihlas k cTraderu.");

        using var requestCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var responseTask = client.OfType<ProtoOAReconcileRes>()
            .Where(response => response.CtidTraderAccountId == _accountId).FirstAsync().ToTask(requestCancellation.Token);
        var apiErrorTask = CreateAccountApiErrorTask(client, _accountId, requestCancellation.Token);
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            await client.SendMessage(new ProtoOAReconcileReq { CtidTraderAccountId = _accountId },
                ProtoOAPayloadType.ProtoOaReconcileReq);
            var response = await CTraderDealHistoryRequestUtilities.WaitForResponseOrApiErrorAsync(
                responseTask, apiErrorTask, TimeSpan.FromSeconds(20), requestCancellation);
            if (response.CtidTraderAccountId != _accountId)
                throw new InvalidDataException("cTrader vrátil reconcile pro jiné ID účtu.");
            return response;
        }
        finally
        {
            requestCancellation.Cancel();
        }
    }

    private static string GetAssetCode(ProtoOAAsset? asset)
    {
        return asset is { HasName: true } && !string.IsNullOrWhiteSpace(asset.Name)
            ? asset.Name.Trim()
            : "";
    }

    private bool TryGetSymbolAssetIds(long symbolId, out long baseAssetId, out long quoteAssetId)
    {
        if (_symbolAssetIdsById.TryGetValue(symbolId, out var ids))
        {
            baseAssetId = ids.BaseAssetId;
            quoteAssetId = ids.QuoteAssetId;
            return true;
        }

        baseAssetId = 0;
        quoteAssetId = 0;
        return false;
    }

    private static decimal Scale(uint moneyDigits)
    {
        if (moneyDigits == 0) return 1m;
        decimal scale = 1m;
        for (uint i = 0; i < moneyDigits; i++) scale /= 10m;
        return scale;
    }

    public string GetRefreshTokenFromLastConnection() => _lastRefreshToken;
    private string _lastRefreshToken = "";

    public async Task<IDisposable> SubscribeSpotsAsync(long symbolId, Action<SpotQuote> onQuote)
    {
        ArgumentNullException.ThrowIfNull(onQuote);
        var client = _client;
        if (client is null || _accountId == 0 || !IsDemoAccount)
            throw new InvalidOperationException("Nejprve se přihlas k demo účtu cTrader.");
        if (!_symbolDetailsById.ContainsKey(symbolId))
            throw new InvalidOperationException($"cTrader neposkytl metadata instrumentu ID {symbolId}.");

        var subscription = client.OfType<ProtoOASpotEvent>()
            .Where(message => message.CtidTraderAccountId == _accountId && message.SymbolId == symbolId)
            .Subscribe(message => onQuote(new SpotQuote(
                message.HasBid ? (decimal)message.Bid / 100000m : null,
                message.HasAsk ? (decimal)message.Ask / 100000m : null,
                DateTimeOffset.UtcNow)));
        try
        {
            var responseTask = client.OfType<ProtoOASubscribeSpotsRes>()
                .Where(response => response.CtidTraderAccountId == _accountId).FirstAsync().ToTask();
            var request = new ProtoOASubscribeSpotsReq { CtidTraderAccountId = _accountId };
            request.SymbolId.Add(symbolId);
            await client.SendMessage(request, ProtoOAPayloadType.ProtoOaSubscribeSpotsReq);
            await responseTask.WaitAsync(TimeSpan.FromSeconds(20));
            return subscription;
        }
        catch
        {
            subscription.Dispose();
            throw;
        }
    }

    public async Task UnsubscribeSpotsAsync(long symbolId)
    {
        var client = _client;
        if (client is null || _accountId == 0 || !IsDemoAccount)
            throw new InvalidOperationException("Nejprve se přihlas k demo účtu cTrader.");

        var responseTask = client.OfType<ProtoOAUnsubscribeSpotsRes>()
            .Where(response => response.CtidTraderAccountId == _accountId).FirstAsync().ToTask();
        var request = new ProtoOAUnsubscribeSpotsReq { CtidTraderAccountId = _accountId };
        request.SymbolId.Add(symbolId);
        await client.SendMessage(request, ProtoOAPayloadType.ProtoOaUnsubscribeSpotsReq);
        await responseTask.WaitAsync(TimeSpan.FromSeconds(20));
    }

    public async Task<DemoTradeReceipt> PlaceMarketOrderAsync(long symbolId, bool buy, long volume,
        decimal stopLoss, decimal? takeProfit, int? maxConcurrentPositions = null,
        decimal? accountCapitalEur = null)
    {
        if (maxConcurrentPositions is < 1)
            throw new ArgumentOutOfRangeException(nameof(maxConcurrentPositions));
        if (accountCapitalEur is <= 0m)
            throw new ArgumentOutOfRangeException(nameof(accountCapitalEur));
        if (!maxConcurrentPositions.HasValue && !accountCapitalEur.HasValue)
            return await PlaceMarketOrderCoreAsync(symbolId, buy, volume, stopLoss, takeProfit);

        await _orderGate.WaitAsync();
        try
        {
            var activePositions = await LoadOpenPositionsAsync();
            if (maxConcurrentPositions.HasValue)
            {
                int activeForSymbol = activePositions.Count(position => position.SymbolId == symbolId);
                if (activeForSymbol >= maxConcurrentPositions.Value)
                    throw new InvalidOperationException($"Počet otevřených pozic ({activeForSymbol}) již dosáhl limitu {maxConcurrentPositions.Value} pro tento instrument.");
            }
            if (accountCapitalEur is decimal capital)
            {
                var expectedMargins = await GetExpectedMarginsAsync(symbolId, [volume]);
                var expectedMargin = expectedMargins.FirstOrDefault(margin => margin.Volume == volume)
                    ?? throw new InvalidOperationException("cTrader nevrátil odhad marže před odesláním příkazu.");
                decimal requiredMargin = buy ? expectedMargin.BuyMargin : expectedMargin.SellMargin;
                if (!OpenPositionUsedMarginMapper.TrySumVerified(activePositions, out decimal activeUsedMargin))
                    throw new InvalidOperationException("Used Margin otevřených pozic není úplná; obchodní příkaz nebyl odeslán.");
                decimal availableCapital = Math.Max(0m, capital - activeUsedMargin);
                if (requiredMargin <= 0m || requiredMargin > availableCapital)
                    throw new InvalidOperationException($"Odhadovaná marže {requiredMargin:N2} EUR převyšuje dostupný kapitál po odečtení otevřených pozic ({availableCapital:N2} EUR); příkaz nebyl odeslán.");
            }
            return await PlaceMarketOrderCoreAsync(symbolId, buy, volume, stopLoss, takeProfit);
        }
        finally
        {
            _orderGate.Release();
        }
    }

    private async Task<DemoTradeReceipt> PlaceMarketOrderCoreAsync(long symbolId, bool buy, long volume,
        decimal stopLoss, decimal? takeProfit)
    {
        var client = _client;
        if (client is null || _accountId == 0 || !IsDemoAccount)
            throw new InvalidOperationException("Otevírání obchodů je povoleno pouze po přihlášení k demo účtu cTrader.");
        if (!HasTradingScope)
            throw new InvalidOperationException("OAuth token má pouze pasivní scope accounts/view. Klikni na Znovu autorizovat a schval scope trading.");
        if (!HasAccountTradingRights)
            throw new InvalidOperationException("Demo účet nemá FULL_ACCESS; zkontroluj účetní práva cTraderu.");
        if (volume <= 0)
            throw new ArgumentOutOfRangeException(nameof(volume), "Objem obchodu musí být kladný.");
        if (stopLoss <= 0m || takeProfit is <= 0m)
            throw new ArgumentOutOfRangeException(nameof(stopLoss), "Ceny SL a TP musí být kladné.");
        if (!_symbolDetailsById.TryGetValue(symbolId, out var symbol) || symbol.LotSize <= 0 ||
            symbol.MinVolume <= 0 || !symbol.HasMaxVolume || symbol.MaxVolume < symbol.MinVolume || symbol.StepVolume <= 0)
            throw new InvalidOperationException("cTrader neposkytl platná metadata minima, maxima a kroku objemu tohoto instrumentu.");
        if (volume < symbol.MinVolume || volume > symbol.MaxVolume ||
            (volume - symbol.MinVolume) % symbol.StepVolume != 0)
            throw new ArgumentOutOfRangeException(nameof(volume), "Objem neodpovídá rozsahu nebo kroku instrumentu.");

        string clientOrderId = "GT" + Guid.NewGuid().ToString("N");
        var executionTask = client.OfType<ProtoOAExecutionEvent>()
            .Where(message => message.CtidTraderAccountId == _accountId &&
                message.Order.ClientOrderId == clientOrderId &&
                (message.ExecutionType == ProtoOAExecutionType.OrderFilled ||
                 message.ExecutionType == ProtoOAExecutionType.OrderRejected))
            .FirstAsync().ToTask();

        var request = new ProtoOANewOrderReq
        {
            CtidTraderAccountId = _accountId,
            SymbolId = symbolId,
            OrderType = ProtoOAOrderType.Market,
            TradeSide = buy ? ProtoOATradeSide.Buy : ProtoOATradeSide.Sell,
            Volume = volume,
            StopLoss = (double)stopLoss,
            ClientOrderId = clientOrderId,
            Label = "GalileoTrading-Demo"
        };
        if (takeProfit.HasValue)
            request.TakeProfit = (double)takeProfit.Value;

        await client.SendMessage(request, ProtoOAPayloadType.ProtoOaNewOrderReq);
        ProtoOAExecutionEvent response;
        try
        {
            response = await executionTask.WaitAsync(TimeSpan.FromSeconds(45));
        }
        catch (TimeoutException ex)
        {
            throw new TimeoutException("cTrader nepotvrdil stav příkazu. Příkaz mohl být proveden; před opakováním zkontroluj otevřené pozice.", ex);
        }
        if (response.ExecutionType == ProtoOAExecutionType.OrderRejected)
            throw new InvalidOperationException($"cTrader odmítl příkaz: {response.ErrorCode}");
        if (response.Position.PositionId <= 0)
            throw new InvalidOperationException("cTrader potvrdil příkaz bez údajů o otevřené pozici.");

        return new DemoTradeReceipt(
            response.Position.PositionId,
            (decimal)response.Position.Price,
            response.Order.ExecutedVolume,
            response.Position.HasStopLoss ? (decimal)response.Position.StopLoss : null,
            response.Position.HasTakeProfit ? (decimal)response.Position.TakeProfit : null);
    }

    public async Task<IReadOnlyList<CandleRow>> LoadM1Async(
        long symbolId,
        DateTimeOffset from,
        DateTimeOffset toExclusive,
        Action<string> log,
        CancellationToken cancellationToken = default,
        HistoricalM1LoadMetrics? metrics = null)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (_client is null || _accountId == 0) throw new InvalidOperationException("Nejprve se přihlas k cTraderu.");
        DateTime fromUtc = from.UtcDateTime;
        DateTime toUtcExclusive = toExclusive.UtcDateTime;
        IReadOnlyList<CandleCoverageRange> intervals = HistoricalM1DownloadService.SplitAtUtcDayBoundaries(
            fromUtc, toUtcExclusive);
        var result = new Dictionary<DateTime, CandleRow>();
        foreach (CandleCoverageRange interval in intervals)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var responseTask = _client.OfType<ProtoOAGetTrendbarsRes>()
                .Where(x => x.CtidTraderAccountId == _accountId && x.SymbolId == symbolId)
                .FirstAsync().ToTask(cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            var requestTimer = Stopwatch.StartNew();
            await _client.SendMessage(new ProtoOAGetTrendbarsReq
            {
                CtidTraderAccountId = _accountId,
                SymbolId = symbolId,
                Period = ProtoOATrendbarPeriod.M1,
                FromTimestamp = new DateTimeOffset(interval.StartUtc).ToUnixTimeMilliseconds(),
                ToTimestamp = new DateTimeOffset(interval.EndUtcExclusive).ToUnixTimeMilliseconds()
            }, ProtoOAPayloadType.ProtoOaGetTrendbarsReq);
            var response = await responseTask.WaitAsync(TimeSpan.FromSeconds(30), cancellationToken);
            requestTimer.Stop();
            metrics?.AddRequest(requestTimer.Elapsed);
            int chunkDuplicateCount = 0;
            foreach (var bar in response.Trendbar)
            {
                DateTime timeUtc = DateTimeOffset.FromUnixTimeSeconds(bar.UtcTimestampInMinutes * 60).UtcDateTime;
                if (timeUtc < interval.StartUtc || timeUtc >= interval.EndUtcExclusive)
                    continue;
                decimal low = (decimal)bar.Low / 100000m;
                var candle = new CandleRow
                {
                    TimeUtc = timeUtc,
                    Low = low,
                    High = low + (decimal)bar.DeltaHigh / 100000m,
                    Open = low + (decimal)bar.DeltaOpen / 100000m,
                    Close = low + (decimal)bar.DeltaClose / 100000m,
                    TickVolume = (long)bar.Volume
                };
                if (result.TryGetValue(timeUtc, out CandleRow? existing))
                {
                    chunkDuplicateCount++;
                    if (existing.Open != candle.Open || existing.High != candle.High || existing.Low != candle.Low ||
                        existing.Close != candle.Close || existing.TickVolume != candle.TickVolume)
                    {
                        metrics?.AddDuplicateCandles(chunkDuplicateCount);
                        throw new InvalidOperationException($"cTrader vrátil konfliktní historickou M1 svíčku {timeUtc:O}.");
                    }
                    continue;
                }
                result.Add(timeUtc, candle);
            }
            metrics?.AddDuplicateCandles(chunkDuplicateCount);
            log($"Historie: {result.Count:N0} svíček načteno...");
            var throttleTimer = Stopwatch.StartNew();
            try
            {
                await Task.Delay(250, cancellationToken); // Rezerva vůči limitu historických požadavků.
            }
            finally
            {
                throttleTimer.Stop();
                metrics?.AddThrottle(throttleTimer.Elapsed);
            }
        }
        return result.Values.OrderBy(candle => candle.TimeUtc).ToArray();
    }

    public async Task<CTraderDealHistorySnapshot> LoadDemoDealHistoryAsync(
        long expectedAccountId,
        long symbolId,
        string instrumentCode,
        DateTimeOffset fromInclusive,
        DateTimeOffset toExclusive,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        OpenClient? client = _client;
        if (client is null || _accountId == 0 || !IsConnected)
            throw new InvalidOperationException("Nejprve se přihlas k cTraderu.");
        if (!IsDemoAccount)
            throw new InvalidOperationException("Historii dealů lze tímto diagnostickým exportem číst pouze z demo účtu.");
        if (expectedAccountId != _accountId)
            throw new InvalidOperationException("ID účtu v diagnostice neodpovídá aktuálně autorizovanému cTrader účtu.");
        if (string.IsNullOrWhiteSpace(_accountCurrency))
            throw new InvalidOperationException("Účetní měna demo účtu není načtena; dealové částky nelze bezpečně označit.");
        if (symbolId <= 0 || !_symbolDetailsById.ContainsKey(symbolId))
            throw new ArgumentOutOfRangeException(nameof(symbolId), "SymbolId nepatří do aktuálně autorizovaného účtu.");
        ArgumentException.ThrowIfNullOrWhiteSpace(instrumentCode);
        InstrumentCatalogItem requestedInstrument = Symbols.FirstOrDefault(symbol => symbol.Id == symbolId)
            ?? throw new InvalidOperationException($"cTrader neposkytl katalogové metadata instrumentu ID {symbolId}.");
        if (!string.Equals(requestedInstrument.Code, instrumentCode, StringComparison.Ordinal))
            throw new InvalidOperationException("Kód instrumentu neodpovídá aktuálnímu SymbolId.");
        Dictionary<long, CTraderDealSymbolIdentity> symbolIdentities = Symbols
            .Where(symbol => symbol.Id > 0)
            .GroupBy(symbol => symbol.Id)
            .ToDictionary(group => group.Key, group =>
            {
                InstrumentCatalogItem symbol = group.First();
                return new CTraderDealSymbolIdentity
                {
                    SymbolId = symbol.Id,
                    SymbolCode = symbol.Code,
                    SymbolName = string.IsNullOrWhiteSpace(symbol.Name) ? null : symbol.Name
                };
            });

        var (fromUtc, toUtc) = CTraderDealHistoryRequestUtilities.NormalizeAndValidateInterval(fromInclusive, toExclusive);

        const long maximumSupportedTimestampMilliseconds = 2_147_483_646_000;
        long fromMilliseconds = fromUtc.ToUnixTimeMilliseconds();
        long toMilliseconds = toUtc.ToUnixTimeMilliseconds();
        if (toMilliseconds > maximumSupportedTimestampMilliseconds)
            throw new ArgumentOutOfRangeException(nameof(toExclusive),
                "cTrader DealList nepodporuje koncový čas po 19. lednu 2038.");
        const int maximumRows = 10_000;

        DateTimeOffset startedAtUtc = DateTimeOffset.UtcNow;
        using var requestCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var responseTask = client.OfType<ProtoOADealListRes>()
            .Where(response => response.CtidTraderAccountId == expectedAccountId)
            .FirstAsync().ToTask(requestCancellation.Token);
        var apiErrorTask = CreateAccountApiErrorTask(client, expectedAccountId, requestCancellation.Token);
        cancellationToken.ThrowIfCancellationRequested();
        ProtoOADealListRes response;
        try
        {
            await client.SendMessage(new ProtoOADealListReq
            {
                CtidTraderAccountId = expectedAccountId,
                FromTimestamp = fromMilliseconds,
                ToTimestamp = toMilliseconds,
                MaxRows = maximumRows
            }, ProtoOAPayloadType.ProtoOaDealListReq);

            response = await CTraderDealHistoryRequestUtilities.WaitForResponseOrApiErrorAsync(
                responseTask, apiErrorTask, TimeSpan.FromSeconds(45), requestCancellation);
        }
        finally
        {
            requestCancellation.Cancel();
        }
        DateTimeOffset completedAtUtc = DateTimeOffset.UtcNow;
        if (response.CtidTraderAccountId != expectedAccountId)
            throw new InvalidDataException("cTrader vrátil historii dealů pro jiné ID účtu.");
        return CTraderDealHistoryMapper.MapHistory(
            response.Deal,
            expectedAccountId,
            symbolId,
            instrumentCode,
            _accountCurrency,
            fromUtc,
            toUtc,
            startedAtUtc,
            completedAtUtc,
            response.HasHasMore ? response.HasMore : null,
            requestedInstrument.Name,
            symbolIdentities,
            maximumRows);
    }

    private static Task<ProtoOAErrorRes> CreateAccountApiErrorTask(
        OpenClient client,
        long expectedAccountId,
        CancellationToken cancellationToken) =>
        client.OfType<ProtoOAErrorRes>()
            .Where(response => !response.HasCtidTraderAccountId || response.CtidTraderAccountId == expectedAccountId)
            .FirstAsync()
            .ToTask(cancellationToken);

    private async Task<string> GetAuthorizationCodeAsync(string clientId, string redirectUri)
    {
        var uri = new Uri(redirectUri);
        if (uri.Host is not ("127.0.0.1" or "localhost") || uri.Scheme != "http")
            throw new InvalidOperationException("Pro tuto desktopovou verzi použij lokální HTTP Redirect URI, např. http://127.0.0.1:43821/.");

        var port = uri.Port;
        using var listener = new TcpListener(IPAddress.Loopback, port);
        listener.Start();
        var callbackTask = ReceiveCallbackAsync(listener);
        var authUrl = "https://id.ctrader.com/my/settings/openapi/grantingaccess/?" +
            "client_id=" + Uri.EscapeDataString(clientId) +
            "&redirect_uri=" + Uri.EscapeDataString(redirectUri) +
            "&scope=trading&product=web";
        Process.Start(new ProcessStartInfo(authUrl) { UseShellExecute = true });
        try
        {
            return await callbackTask.WaitAsync(TimeSpan.FromMinutes(3));
        }
        finally
        {
            listener.Stop();
        }
    }

    private static async Task<string> ReceiveCallbackAsync(TcpListener listener)
    {
        using var tcp = await listener.AcceptTcpClientAsync();
        await using var stream = tcp.GetStream();
        using var reader = new StreamReader(stream, Encoding.ASCII, detectEncodingFromByteOrderMarks: false, bufferSize: 1024, leaveOpen: true);
        string? requestLine = await reader.ReadLineAsync();
        while (!string.IsNullOrEmpty(await reader.ReadLineAsync())) { }
        string html = "<html><body><h2>cTrader autorizace přijata.</h2><p>Můžeš zavřít toto okno a vrátit se do Trading Manageru.</p></body></html>";
        byte[] body = Encoding.UTF8.GetBytes(html);
        string header = $"HTTP/1.1 200 OK\r\nContent-Type: text/html; charset=utf-8\r\nContent-Length: {body.Length}\r\nConnection: close\r\n\r\n";
        byte[] headerBytes = Encoding.ASCII.GetBytes(header);
        await stream.WriteAsync(headerBytes);
        await stream.WriteAsync(body);
        await stream.FlushAsync();

        if (string.IsNullOrWhiteSpace(requestLine)) throw new InvalidOperationException("Lokální OAuth callback neobsahuje HTTP požadavek.");
        string[] parts = requestLine.Split(' ');
        if (parts.Length < 2) throw new InvalidOperationException("Neplatná OAuth callback URL.");
        var callbackUri = new Uri("http://localhost" + parts[1]);
        var query = System.Web.HttpUtility.ParseQueryString(callbackUri.Query);
        string? error = query["error"];
        if (!string.IsNullOrEmpty(error)) throw new InvalidOperationException("cTrader OAuth chyba: " + error + " " + query["error_description"]);
        return query["code"] ?? throw new InvalidOperationException("V OAuth callbacku chybí autorizační kód.");
    }

    private async Task<TokenResponse> ExchangeCodeAsync(string clientId, string secret, string redirectUri, string code)
    {
        string url = "https://openapi.ctrader.com/apps/token?" +
            "grant_type=authorization_code&code=" + Uri.EscapeDataString(code) +
            "&redirect_uri=" + Uri.EscapeDataString(redirectUri) +
            "&client_id=" + Uri.EscapeDataString(clientId) +
            "&client_secret=" + Uri.EscapeDataString(secret);
        using var response = await _http.GetAsync(url);
        string json = await response.Content.ReadAsStringAsync();
        response.EnsureSuccessStatusCode();
        var token = JsonSerializer.Deserialize<TokenResponse>(json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
            ?? throw new InvalidOperationException("Neplatná odpověď token endpointu.");
        if (!string.IsNullOrEmpty(token.ErrorCode)) throw new InvalidOperationException($"Token endpoint: {token.ErrorCode} {token.Description}");
        _lastRefreshToken = token.RefreshToken;
        return token;
    }

    private async Task<TokenResponse> RefreshTokenAsync(string clientId, string secret, string refreshToken)
    {
        string url = "https://openapi.ctrader.com/apps/token?" +
            "grant_type=refresh_token&refresh_token=" + Uri.EscapeDataString(refreshToken) +
            "&client_id=" + Uri.EscapeDataString(clientId) +
            "&client_secret=" + Uri.EscapeDataString(secret);
        using var response = await _http.PostAsync(url, content: null);
        string json = await response.Content.ReadAsStringAsync();
        response.EnsureSuccessStatusCode();
        var token = JsonSerializer.Deserialize<TokenResponse>(json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
            ?? throw new InvalidOperationException("Neplatná odpověď při obnově tokenu.");
        if (!string.IsNullOrEmpty(token.ErrorCode)) throw new InvalidOperationException($"Token endpoint: {token.ErrorCode} {token.Description}");
        _lastRefreshToken = token.RefreshToken;
        return token;
    }

    public void Dispose()
    {
        _clientErrorSubscription?.Dispose();
        _clientErrorSubscription = null;
        _client?.Dispose();
        _http.Dispose();
    }

    private sealed class TokenResponse
    {
        public string AccessToken { get; set; } = "";
        public string RefreshToken { get; set; } = "";
        public int ExpiresIn { get; set; }
        public string? ErrorCode { get; set; }
        public string? Description { get; set; }
    }
}
