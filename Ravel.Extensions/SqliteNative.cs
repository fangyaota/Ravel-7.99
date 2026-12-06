using Microsoft.Data.Sqlite;

namespace Ravel.Extensions;

using Ravel.Runtime;
using static Ravel.Runtime.PluginKit;

[RavelModule("Native")]
internal static class SqliteNative
{
    private static readonly Dictionary<int, SqliteConnection> Opened = [];
    private static int _next;

    [RavelFn("SqliteOpen")]
    public static RuntimeValue Open(RuntimeValue path) => Io(Messages.T("ext.sqlite.op_open"), () =>
    {
        var p = PathOf(path, "SqliteOpen");
        var conn = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = p }.ToString());
        conn.Open();
        var id = ++_next;
        Opened[id] = conn;
        return IntVal.Of(id);
    });

    [RavelFn("SqliteClose")]
    public static RuntimeValue Close(RuntimeValue handle) => Io(Messages.T("ext.sqlite.op_close"), () =>
    {
        var id = Int(handle, Messages.T("ext.sqlite.arg_handle", "SqliteClose"));
        if (Opened.Remove(id, out var conn))
        {

            SqliteConnection.ClearPool(conn);
            conn.Dispose();
        }
        return Void;
    });

    [RavelFn("SqliteExec")]
    public static RuntimeValue Exec(RuntimeValue handle, RuntimeValue sql, RuntimeValue args) => Sql(Messages.T("ext.sqlite.op_exec"), () =>
    {
        using var cmd = Command(handle, sql, args);
        return IntVal.Of(cmd.ExecuteNonQuery());
    });

    [RavelFn("SqliteQuery")]
    public static RuntimeValue Query(RuntimeValue handle, RuntimeValue sql, RuntimeValue args) => Sql(Messages.T("ext.sqlite.op_query"), () =>
    {
        using var cmd = Command(handle, sql, args);
        using var reader = cmd.ExecuteReader();

        var columns = new List<RuntimeValue>();
        for (var i = 0; i < reader.FieldCount; i++) columns.Add(new StringVal(reader.GetName(i)));

        var rows = new List<RuntimeValue>();
        while (reader.Read())
        {
            var row = new List<RuntimeValue>();
            for (var i = 0; i < reader.FieldCount; i++) row.Add(FromSql(reader.GetValue(i)));
            rows.Add(new ListVal(row));
        }

        return new DictVal(new Dictionary<RuntimeValue, RuntimeValue>
        {
            [new StringVal("columns")] = new ListVal(columns),
            [new StringVal("rows")] = new ListVal(rows),
        });
    });

    [RavelFn("SqliteLastId")]
    public static RuntimeValue LastId(RuntimeValue handle) => Sql(Messages.T("ext.sqlite.op_last_rowid"), () =>
    {
        using var cmd = Connection(handle, "SqliteLastId").CreateCommand();
        cmd.CommandText = "select last_insert_rowid()";
        return new BigIntVal(Convert.ToInt64(cmd.ExecuteScalar()));
    });

    private static SqliteConnection Connection(RuntimeValue h, string what)
    {
        var id = Int(h, Messages.T("ext.sqlite.arg_handle", what));
        return Opened.TryGetValue(id, out var c)
            ? c
            : throw Fail(Messages.T("ext.sqlite.closed", id), ErrorKind.Value);
    }

    private static SqliteCommand Command(RuntimeValue handle, RuntimeValue sql, RuntimeValue args)
    {
        var cmd = Connection(handle, Messages.T("ext.sqlite.op_exec")).CreateCommand();
        cmd.CommandText = Text(sql, "SQL").Value;

        if (args is DictVal d)
            foreach (var (k, v) in d.Entries)
            {
                var name = Text(k, Messages.T("ext.sqlite.arg_param_name")).Value;
                cmd.Parameters.AddWithValue(name.StartsWith('@') ? name : "@" + name, ToSql(v) ?? DBNull.Value);
            }

        return cmd;
    }

    private static object? ToSql(RuntimeValue v) => v switch
    {
        VoidVal => null,
        IntVal i => i.Value,
        RealVal f => f.Value,
        StringVal s => s.Value,
        CharVal c => c.Value.ToString(),
        BoolVal b => b.Value ? 1 : 0,
        BigIntVal g => (long)g.Value,
        ListVal l => Bytes(l, Messages.T("ext.sqlite.arg_sql_param")),
        _ => throw Fail(
            Messages.T("ext.sqlite.param_unstorable", v.Type), ErrorKind.Type),
    };

    private static RuntimeValue FromSql(object? o) => o switch
    {
        null or DBNull => Void,
        long l => l is >= int.MinValue and <= int.MaxValue ? IntVal.Of((int)l) : new BigIntVal(l),
        double d => new RealVal(d),
        string s => new StringVal(s),
        byte[] b => BytesList(b),
        _ => new StringVal(o.ToString() ?? ""),
    };

    private static RuntimeValue Sql(string what, Func<RuntimeValue> body)
    {
        try
        {
            return body();
        }
        catch (SqliteException ex)
        {
            throw Fail(Messages.T("ext.sqlite.operation_failed", what, ex.Message), ErrorKind.Value);
        }
        catch (InvalidOperationException ex)
        {
            throw Fail(Messages.T("ext.sqlite.operation_failed", what, ex.Message), ErrorKind.Value);
        }
    }

    private static RuntimeValue Io(string what, Func<RuntimeValue> body)
    {
        try
        {
            return body();
        }
        catch (Exception ex) when (ex is SqliteException or IOException or InvalidOperationException
                                   or ArgumentException or UnauthorizedAccessException)
        {
            throw Fail(Messages.T("ext.sqlite.operation_failed", what, ex.Message), ErrorKind.Io);
        }
    }
}
