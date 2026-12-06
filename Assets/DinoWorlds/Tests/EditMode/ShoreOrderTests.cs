using NUnit.Framework;
using DinoWorlds.Sim;

namespace DinoWorlds.Tests
{
    /// <summary>M4 goal 7: shore badges are numbered in order along the beaches on every isle (README).</summary>
    public class ShoreOrderTests
    {
        [Test]
        public void EveryIsleNumbersItsShoresAlongTheBeaches()
        {
            for (int i = 0; i < IsleLayout.IsleCount; i++)
            {
                var isle = IsleLayout.ById(i);
                int n = isle.ShoreSlots.Length;
                var byNumber = new int[n + 1];
                for (int s = 0; s < n; s++)
                {
                    int num = isle.ShoreNumber(s);
                    Assert.That(num, Is.InRange(1, n), isle.Name);
                    Assert.AreEqual(0, byNumber[num], isle.Name + ": number " + num + " used twice");
                    byNumber[num] = s + 1;
                }
                // walking 1..N: north (east to west), west (north to south), south (west to east), east (south to north)
                for (int k = 2; k <= n; k++)
                {
                    var a = isle.ShoreSlots[byNumber[k - 1] - 1]; var b = isle.ShoreSlots[byNumber[k] - 1];
                    int ba = IsleLayout.BeachOf(a, isle.Width, isle.Height), bb = IsleLayout.BeachOf(b, isle.Width, isle.Height);
                    Assert.LessOrEqual(ba, bb, isle.Name + ": shore " + k + " jumps back to an earlier beach");
                    if (ba != bb) continue;
                    if (ba == 0) Assert.Less(b.X, a.X, isle.Name + " north beach runs east to west");
                    if (ba == 1) Assert.Less(b.Y, a.Y, isle.Name + " west beach runs north to south");
                    if (ba == 2) Assert.Greater(b.X, a.X, isle.Name + " south beach runs west to east");
                    if (ba == 3) Assert.Greater(b.Y, a.Y, isle.Name + " east beach runs south to north");
                }
            }
        }

        [Test]
        public void CalderaBadgesNoLongerJumpBetweenTheWestAndEastBeaches()
        {
            // slot ids are scan order (north to south rows); before M4 the badge was id + 1, so W and E alternated 4..9
            CollectionAssert.AreEqual(new[] { 3, 2, 1, 15, 14, 4, 13, 5, 6, 7, 8, 9, 10, 11, 12 }, IsleLayout.ById(3).ShoreNumbers);
            CollectionAssert.AreEqual(new[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10 }, IsleLayout.ById(0).ShoreNumbers, "Driftwood unchanged");
            CollectionAssert.AreEqual(new[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11 }, IsleLayout.ById(2).ShoreNumbers, "Pinecrest unchanged");
        }

        [Test]
        public void EveryIsleShowsAtLeastOneRiskyShore()
        {
            // M4 goal 8: Driftwood had no red ring; its clearly-worst shore is now flagged
            for (int i = 0; i < IsleLayout.IsleCount; i++) StringAssert.Contains("R", IsleLayout.InfoOf(i).Landings, IsleLayout.InfoOf(i).Name);
        }
    }
}
