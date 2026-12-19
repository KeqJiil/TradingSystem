using System.Runtime.InteropServices;
using Matcher.Core;
using Matcher.Core.Enums;
using Xunit;

namespace Matcher.Tests;

public class IndexOrderTests
{
    [Fact]
    public void Set_NewKey_CanBeFound()
    {
        var table = new IndexOrder();

        var key = Guid.CreateVersion7(); 
        table.Set(key, 10);

        var res = table.Get(key);
        
        Assert.Equal(10, res);
    }

    [Fact]
    public void Set_ExistingKey_ReturnsMinusOneAndKeepsSlot()
    {
        var table = new IndexOrder();

        var key = Guid.CreateVersion7(); 
        table.Set(key, 10);
        var setRes = table.Set(key, 15);
        var res = table.Get(key);
        
        Assert.Equal(-1, setRes);
        Assert.Equal(10, res);
    }

    [Fact]
    public void Set_KeyWithTakenHome_StoredAfterHomeAndFound()
    {
        var table = new IndexOrder(Capacity);

        var key = KeyWithHome(1);
        var key2 = KeyWithHome(1);
        table.Set(key, 10);
        table.Set(key2, 11);

        var res = table.Get(key2);

        Assert.Equal(11, res);
        Assert.Equal(2, table.CellOf(key2));
    }

    [Fact]
    public void Set_AfterRemove_ReusesFreedCell()
    {
        var table = new IndexOrder(Capacity);

        var first = KeyWithHome(2);
        var second = KeyWithHome(2);

        table.Set(first, 1);
        table.Remove(first);
        var setRes = table.Set(second, 20);

        Assert.Equal(0, setRes);
        Assert.Equal(2, table.CellOf(second));
        Assert.Equal(20, table.Get(second));
        Assert.Equal(-1, table.Get(first));
    }

    [Fact]
    public void Get_MissingKey_ReturnsMinusOne()
    {
        var table = new IndexOrder();

        var res = table.Get(Guid.CreateVersion7());
        
        Assert.Equal(-1, res);
    }

    [Fact]
    public void Get_MissingKeyWithTakenHome_ReturnsMinusOne()
    {
        var table = new IndexOrder(Capacity);

        var key = KeyWithHome(1);
        var key2 = KeyWithHome(1);
        table.Set(key, 10);

        var res = table.Get(key2);
        
        Assert.Equal(-1, res);
    }

    [Fact]
    public void Remove_ExistingKey_GetReturnsMinusOne()
    {
        var table = new IndexOrder(Capacity);

        var key = Guid.CreateVersion7();
        table.Set(key, 11);
        table.Remove(key);
        var res = table.Get(key);
        
        Assert.Equal(-1, res);
    }

    [Fact]
    public void Remove_MissingKey_ReturnsMinusOne()
    {
        var table = new IndexOrder();

        var res = table.Remove(Guid.CreateVersion7());
        
        Assert.Equal(-1, res);
    }

    [Fact]
    public void Remove_Twice_SecondReturnsMinusOne()
    {
        var table = new IndexOrder();

        var key = Guid.CreateVersion7();

        table.Set(key, 123);
        var res = table.Remove(key);
        var res2 = table.Remove(key);
        
        Assert.Equal(0, res);
        Assert.Equal(-1, res2);
    }

    [Fact]
    public void Remove_MiddleOfChain_RestStillFound()
    {
        var key1 = KeyWithHome(1);
        var key2 = KeyWithHome(1);
        var key3 = KeyWithHome(1);

        var table = new IndexOrder(Capacity);

        table.Set(key1, 1);
        table.Set(key2, 2);
        table.Set(key3, 3);

        table.Remove(key2);

        var place1 = table.CellOf(key1);
        var place3 = table.CellOf(key3);
        var get1 = table.Get(key1);
        var get2 = table.Get(key3);
        
        Assert.Equal(1, get1);
        Assert.Equal(3, get2);
        Assert.Equal(1, place1);
        Assert.Equal(2, place3);
    }

    [Fact]
    public void Remove_HeadOfChain_FollowerMovesIntoHole()
    {
        var key1 = KeyWithHome(1);
        var key2 = KeyWithHome(1);

        var table = new IndexOrder(Capacity);

        table.Set(key1, 1);
        table.Set(key2, 2);

        var before1 = table.CellOf(key1);
        var before2 = table.CellOf(key2);

        table.Remove(key1);

        var after2 = table.CellOf(key2);

        Assert.Equal(1, before1);
        Assert.Equal(2, before2);
        Assert.Equal(1, after2);
        Assert.Equal(2, table.Get(key2));
        Assert.Equal(-1, table.Get(key1));
    }

    [Fact]
    public void Remove_FollowerAtItsHome_StaysInPlace()
    {
        var table = new IndexOrder(Capacity);

        var a = KeyWithHome(2);
        var b = KeyWithHome(2);
        var c = KeyWithHome(4);
        var d = KeyWithHome(3);
        table.Set(a, 1);
        table.Set(b, 2);
        table.Set(c, 3);
        table.Set(d, 4);

        table.Remove(b);

        Assert.Equal(2, table.CellOf(a));
        Assert.Equal(3, table.CellOf(d));
        Assert.Equal(4, table.CellOf(c));
        Assert.Equal(1, table.Get(a));
        Assert.Equal(3, table.Get(c));
        Assert.Equal(4, table.Get(d));
        Assert.Equal(-1, table.Get(b));
    }

    [Fact]
    public void Remove_FollowerHomedAfterHole_StaysInPlace()
    {
        var table = new IndexOrder(Capacity);

        var a = KeyWithHome(2);
        var b = KeyWithHome(2);
        var c = KeyWithHome(4);
        var e = KeyWithHome(4);
        table.Set(a, 1);
        table.Set(b, 2);
        table.Set(c, 3);
        table.Set(e, 4);

        table.Remove(b);

        Assert.Equal(2, table.CellOf(a));
        Assert.Equal(4, table.CellOf(c));
        Assert.Equal(5, table.CellOf(e));
        Assert.Equal(1, table.Get(a));
        Assert.Equal(3, table.Get(c));
        Assert.Equal(4, table.Get(e));
        Assert.Equal(-1, table.Get(b));
    }

    [Fact]
    public void Remove_ChainWrapsAround_RestStillFound()
    {
        var table = new IndexOrder(Capacity);

        var a = KeyWithHome(6);
        var b = KeyWithHome(6);
        var c = KeyWithHome(7);
        var d = KeyWithHome(6);
        table.Set(a, 1);
        table.Set(b, 2);
        table.Set(c, 3);
        table.Set(d, 4);

        table.Remove(a);

        Assert.Equal(6, table.CellOf(b));
        Assert.Equal(7, table.CellOf(c));
        Assert.Equal(0, table.CellOf(d));
        Assert.Equal(2, table.Get(b));
        Assert.Equal(3, table.Get(c));
        Assert.Equal(4, table.Get(d));

        var table2 = new IndexOrder(Capacity);

        var a2 = KeyWithHome(7);
        var b2 = KeyWithHome(0);
        var c2 = KeyWithHome(7);
        table2.Set(a2, 1);
        table2.Set(b2, 2);
        table2.Set(c2, 3);

        table2.Remove(a2);

        Assert.Equal(0, table2.CellOf(b2));
        Assert.Equal(7, table2.CellOf(c2));
        Assert.Equal(2, table2.Get(b2));
        Assert.Equal(3, table2.Get(c2));
    }

    [Fact]
    public void Remove_ShiftedKeySetAgain_ReturnsMinusOne()
    {
        var table = new IndexOrder(Capacity);

        var a = KeyWithHome(2);
        var b = KeyWithHome(2);
        table.Set(a, 1);
        table.Set(b, 2);

        table.Remove(a);
        var res = table.Set(b, 99);

        Assert.Equal(-1, res);
        Assert.Equal(2, table.Get(b));
        Assert.Equal(2, table.CellOf(b));
    }

    [Fact]
    public void SetAndRemove_ManyCycles_AllLiveKeysFound()
    {
        var table = new IndexOrder(16);
        var expected = new Dictionary<Guid, int>();
        var keys = RandomKeys(48);
        var rnd = new Random(7);

        for (var i = 0; i < 5000; i++)
        {
            var key = keys[rnd.Next(keys.Length)];

            if (rnd.Next(2) == 0 && expected.Count < 16)
                Assert.Equal(expected.TryAdd(key, i) ? 0 : -1, table.Set(key, i));
            else
                Assert.Equal(expected.Remove(key) ? 0 : -1, table.Remove(key));

            AssertAllFound(table, expected);
        }
    }

    [Fact]
    public void ReadFrom_ChainWrapsAround_RestoresSameTable()
    {
        var table = new IndexOrder(Capacity);

        var a = KeyWithHome(6);
        var b = KeyWithHome(6);
        var c = KeyWithHome(7);
        var d = KeyWithHome(6);
        table.Set(a, 1);
        table.Set(b, 2);
        table.Set(c, 3);
        table.Set(d, 4);
        table.Remove(a);
        var snapshot = Snapshot(table);

        var restored = new IndexOrder(Capacity);
        restored.Set(KeyWithHome(3), 9);
        var res = restored.ReadFrom(snapshot, out var read);

        Assert.Equal(Errors.None, res);
        Assert.Equal(snapshot.Length, read);
        Assert.Equal(snapshot, Snapshot(restored));
        Assert.Equal(2, restored.Get(b));
        Assert.Equal(3, restored.Get(c));
        Assert.Equal(4, restored.Get(d));
        Assert.Equal(-1, restored.Get(a));
    }

    [Theory]
    [InlineData(3)]
    [InlineData(8)]
    public void ReadFrom_DifferentCapacity_ReturnsError(int capacity)
    {
        var snapshot = Snapshot(new IndexOrder(Capacity));

        var res = new IndexOrder(capacity).ReadFrom(snapshot, out _);

        Assert.Equal(Errors.InvalidOperation, res);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(5)]
    public void ReadFrom_WrongCount_ReturnsError(int count)
    {
        var table = new IndexOrder(Capacity);
        table.Set(KeyWithHome(1), 1);
        table.Set(KeyWithHome(1), 2);
        var snapshot = Snapshot(table);
        MemoryMarshal.Write(snapshot, count);

        var res = new IndexOrder(Capacity).ReadFrom(snapshot, out _);

        Assert.Equal(Errors.InvalidOperation, res);
    }

    [Fact]
    public void ReadFrom_Truncated_ReturnsError()
    {
        var snapshot = Snapshot(new IndexOrder(Capacity));

        for (var length = 0; length < snapshot.Length; length++)
        {
            var res = new IndexOrder(Capacity).ReadFrom(snapshot.AsSpan(0, length), out _);

            Assert.Equal(Errors.InvalidOperation, res);
        }
    }

    private static byte[] Snapshot(IndexOrder table)
    {
        var buffer = new byte[table.SnapshotSize];
        var written = table.WriteTo(buffer);
        return buffer[..written];
    }

    private static void AssertAllFound(IndexOrder table, Dictionary<Guid, int> expected)
    {
        foreach (var (key, slot) in expected)
            Assert.Equal(slot, table.Get(key));
    }

    private const int Capacity = 4;
    private const uint TableSize = 8;

    private readonly Random _rnd = new(42);

    private Guid[] RandomKeys(int count)
    {
        var keys = new Guid[count];
        var bytes = new byte[16];
        for (var i = 0; i < count; i++)
        {
            _rnd.NextBytes(bytes);
            keys[i] = new Guid(bytes);
        }

        return keys;
    }

    private Guid KeyWithHome(uint home)
    {
        var bytes = new byte[16];
        while (true)
        {
            _rnd.NextBytes(bytes);
            var key = new Guid(bytes);
            if (((uint)key.GetHashCode() & (TableSize - 1)) == home) return key;
        }
    }
}
