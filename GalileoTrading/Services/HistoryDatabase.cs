using Microsoft.Data.Sqlite;
using GalileoTrading.Models;

namespace GalileoTrading.Services;

public sealed class HistoryDatabase
{
    private readonly string _connectionString = new SqliteConnectionStringBuilder
    {
        DataSource = Path.Combine(AppContext.BaseDirectory, "galileotrading.db")
    }.ToString();

    public async Task SaveCandlesAsync(long accountId, long symbolId, string symbolName, IEnumerable<CandleRow> candles)
    {
        await using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync();
        var create = connection.CreateCommand();
        create.CommandText = """
            CREATE TABLE IF NOT EXISTS Candles (
                AccountId INTEGER NOT NULL,
                SymbolId INTEGER NOT NULL,
                SymbolName TEXT NOT NULL,
                Timeframe TEXT NOT NULL,
                TimeUtc TEXT NOT NULL,
                Open REAL NOT NULL,
                High REAL NOT NULL,
                Low REAL NOT NULL,
                Close REAL NOT NULL,
                TickVolume INTEGER NOT NULL,
                PRIMARY KEY (AccountId, SymbolId, Timeframe, TimeUtc)
            );
            CREATE INDEX IF NOT EXISTS IX_Candles_Symbol_Time ON Candles(SymbolId, TimeUtc);
            """;
        await create.ExecuteNonQueryAsync();

        await using var transaction = await connection.BeginTransactionAsync();
        foreach (var candle in candles)
        {
            var command = connection.CreateCommand();
            command.Transaction = (SqliteTransaction)transaction;
            command.CommandText = """
                INSERT OR REPLACE INTO Candles
                (AccountId, SymbolId, SymbolName, Timeframe, TimeUtc, Open, High, Low, Close, TickVolume)
                VALUES ($account, $symbol, $name, 'M1', $time, $open, $high, $low, $close, $volume);
                """;
            command.Parameters.AddWithValue("$account", accountId);
            command.Parameters.AddWithValue("$symbol", symbolId);
            command.Parameters.AddWithValue("$name", symbolName);
            command.Parameters.AddWithValue("$time", candle.TimeUtc.ToString("O"));
            command.Parameters.AddWithValue("$open", (double)candle.Open);
            command.Parameters.AddWithValue("$high", (double)candle.High);
            command.Parameters.AddWithValue("$low", (double)candle.Low);
            command.Parameters.AddWithValue("$close", (double)candle.Close);
            command.Parameters.AddWithValue("$volume", candle.TickVolume);
            await command.ExecuteNonQueryAsync();
        }
        await transaction.CommitAsync();
    }
}
