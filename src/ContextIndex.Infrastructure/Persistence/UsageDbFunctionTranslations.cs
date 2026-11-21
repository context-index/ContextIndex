using System.Linq.Expressions;
using ContextIndex.Modules.Reports;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Query.SqlExpressions;
using Microsoft.EntityFrameworkCore.Storage;

namespace ContextIndex.Infrastructure.Persistence;

/// <summary>Provider-specific SQL for <see cref="UsageDbFunctions"/> (modules stay provider-agnostic).</summary>
internal static class UsageDbFunctionTranslations
{
    private const long TicksPerMinute = TimeSpan.TicksPerMinute;
    private const long TicksPerDay = TimeSpan.TicksPerDay;
    // DateOnly.DayNumber of 1970-01-01.
    private static readonly int UnixEpochDayNumber = DateOnly.FromDateTime(DateTime.UnixEpoch).DayNumber;

    public static void Register(ModelBuilder builder, bool sqlite)
    {
        var method = typeof(UsageDbFunctions).GetMethod(nameof(UsageDbFunctions.UtcDayNumber))!;
        builder.HasDbFunction(method).HasTranslation(args => sqlite ? SqliteUtcDayNumber(args[0]) : PostgresUtcDayNumber(args[0]));
    }

    /// <summary>
    /// SQLite stores DateTimeOffset with EF's <c>DateTimeOffsetToBinaryConverter</c>: <c>((ticks / 1000) &lt;&lt; 11) | (offset minutes &amp; 0x7FF)</c>
    /// with the ticks of the local (offset) time. UTC day = (local ticks - offset ticks) / ticks per day.
    /// </summary>
    private static SqlExpression SqliteUtcDayNumber(SqlExpression value)
    {
        var integer = new LongTypeMapping("INTEGER");
        var boolean = new BoolTypeMapping("INTEGER");
        SqlExpression Constant(long v) => new SqlConstantExpression(v, typeof(long), integer);
        SqlExpression Binary(ExpressionType op, SqlExpression left, SqlExpression right) => new SqlBinaryExpression(op, left, right, typeof(long), integer);

        var localTicks = Binary(ExpressionType.Multiply, Binary(ExpressionType.Divide, value, Constant(2048)), Constant(1000));
        // The offset is an 11-bit two's complement number of minutes.
        var low = Binary(ExpressionType.Modulo, value, Constant(2048));
        var offsetMinutes = new CaseExpression(
            [new CaseWhenClause(new SqlBinaryExpression(ExpressionType.GreaterThanOrEqual, low, Constant(1024), typeof(bool), boolean),
                Binary(ExpressionType.Subtract, low, Constant(2048)))],
            low);
        var utcTicks = Binary(ExpressionType.Subtract, localTicks, Binary(ExpressionType.Multiply, offsetMinutes, Constant(TicksPerMinute)));
        return new SqlBinaryExpression(ExpressionType.Divide, utcTicks, Constant(TicksPerDay), typeof(int), new IntTypeMapping("INTEGER"));
    }

    /// <summary>PostgreSQL: <c>CAST(floor(date_part('epoch', ts) / 86400) AS integer) + 719162</c> (timestamptz epoch seconds are UTC).</summary>
    private static SqlExpression PostgresUtcDayNumber(SqlExpression value)
    {
        var real = new DoubleTypeMapping("double precision");
        var integer = new IntTypeMapping("integer");
        var epoch = new SqlFunctionExpression("date_part", [new SqlConstantExpression("epoch", typeof(string), new StringTypeMapping("text", System.Data.DbType.String)), value],
            nullable: true, argumentsPropagateNullability: [false, true], typeof(double), real);
        var days = new SqlFunctionExpression("floor",
            [new SqlBinaryExpression(ExpressionType.Divide, epoch, new SqlConstantExpression(86400.0, typeof(double), real), typeof(double), real)],
            nullable: true, argumentsPropagateNullability: [true], typeof(double), real);
        return new SqlBinaryExpression(ExpressionType.Add,
            new SqlUnaryExpression(ExpressionType.Convert, days, typeof(int), integer),
            new SqlConstantExpression(UnixEpochDayNumber, typeof(int), integer), typeof(int), integer);
    }
}
