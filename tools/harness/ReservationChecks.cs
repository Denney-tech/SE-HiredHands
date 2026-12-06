using HiredHands.Core;

namespace HiredHands.Harness
{
    /// <summary>Engineers' work lists: different blocks per engineer, take-over of idle list items, expiry.</summary>
    public static class ReservationChecks
    {
        public static void Run()
        {
            Check.Section("Block reservations (engineers' work lists)");

            var r = new BlockReservations();
            string a = BlockReservations.Key(7, 1, 2, 3);
            string b = BlockReservations.Key(7, 1, 2, 4);
            string c = BlockReservations.Key(7, 1, 2, 5);
            Check.That(a != b && a != BlockReservations.Key(8, 1, 2, 3), "keys tell grids and cells apart");

            Check.That(r.TryReserve(1, a, 0), "a free block can be reserved");
            Check.That(r.TryReserve(1, a, 1), "the holder can renew it");
            Check.That(!r.TryReserve(2, a, 2), "another engineer cannot reserve it");
            Check.That(r.IsHeldByOther(2, a, 2) && !r.IsHeldByOther(1, a, 2), "held by other: true for others, false for the holder");

            Check.That(r.TryReserve(1, b, 3) && r.CountHeldBy(1) == 2 && r.IsHeldBy(1, a), "an engineer holds a batch: a second block adds to its list");
            r.SetActive(1, a);
            Check.That(r.IsActiveForOther(2, a, 3) && !r.IsActiveForOther(2, b, 3), "one of them is its active block");
            Check.That(!r.TryTakeOver(2, a, 3), "another engineer cannot take over the active block");
            Check.That(r.TryTakeOver(2, b, 3) && r.IsHeldBy(2, b) && !r.IsHeldBy(1, b) && r.CountHeldBy(1) == 1, "but can take over one it isn't working on yet");
            Check.That(r.TryTakeOver(3, c, 3) && r.IsHeldBy(3, c), "taking over a free block reserves it");
            r.SetActive(3, b);
            Check.That(!r.IsActiveForOther(1, b, 3), "only a block the engineer holds can be its active one");

            r.Release(1, a);
            Check.That(!r.IsHeldBy(1, a) && !r.IsActiveForOther(2, a, 3) && r.TryReserve(2, a, 3), "releasing one block frees it");
            Check.That(r.CountHeldBy(2) == 2, "engineer 2 now holds two");

            Check.That(!r.TryReserve(4, c, 3 + BlockReservations.ExpirySeconds - 0.1), "a reservation renewed recently holds");
            Check.That(r.TryReserve(4, c, 3 + BlockReservations.ExpirySeconds), "one not renewed for 10 s lapses and can be taken");
            Check.That(r.CountHeldBy(3) == 0, "the lapsed holder no longer holds it");

            r.SetActive(2, a);
            r.Release(2);
            Check.That(r.CountHeldBy(2) == 0 && !r.IsHeldByOther(1, a, 20) && !r.IsActiveForOther(1, a, 3), "releasing an engineer frees its whole list");
            r.Release(2);
            Check.That(r.Count == 1, "releasing twice is harmless");
            r.Clear();
            Check.That(r.Count == 0 && r.CountHeldBy(4) == 0, "clear forgets everything");
        }
    }
}
