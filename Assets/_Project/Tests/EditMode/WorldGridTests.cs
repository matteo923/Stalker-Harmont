using System;
using System.Collections.Generic;
using Harmont.World;
using NUnit.Framework;
using UnityEngine;

namespace Harmont.Tests
{
    /// <summary>Conversions, voisinage et noms de scène de <see cref="WorldGrid"/>.</summary>
    public class WorldGridTests
    {
        [Test]
        public void World_IsEightKilometersWide() => Assert.AreEqual(8000f, WorldGrid.WorldSize);

        [TestCase(0f, 0f, 0, 0)]
        [TestCase(249.9f, 249.9f, 0, 0)]
        [TestCase(250f, 0f, 1, 0)]
        [TestCase(0f, 250f, 0, 1)]
        [TestCase(1999.9f, 1999.9f, 7, 7)]
        [TestCase(7999.9f, 7999.9f, 31, 31)]
        public void CellAt_ReturnsCellUnderPosition(float x, float z, int cellX, int cellY)
        {
            Vector2Int cell = WorldGrid.CellAt(new Vector3(x, 42f, z));
            Assert.AreEqual(new Vector2Int(cellX, cellY), cell);
            Assert.IsTrue(WorldGrid.Contains(cell));
        }

        [TestCase(-0.1f, 100f)]
        [TestCase(100f, -0.1f)]
        [TestCase(8000f, 100f)]
        [TestCase(100f, 8000f)]
        public void CellAt_OutsideWorld_IsNotContained(float x, float z) =>
            Assert.IsFalse(WorldGrid.Contains(WorldGrid.CellAt(new Vector3(x, 0f, z))));

        [Test]
        public void OriginAndCenter_AreInMeters()
        {
            Assert.AreEqual(new Vector3(750f, 0f, 500f), WorldGrid.OriginOf(new Vector2Int(3, 2)));
            Assert.AreEqual(new Vector3(875f, 0f, 625f), WorldGrid.CenterOf(new Vector2Int(3, 2)));
        }

        [Test]
        public void EveryCell_RoundTripsAndHasUniqueSceneName()
        {
            var names = new HashSet<string>();
            for (int y = 0; y < WorldGrid.CellsPerSide; y++)
                for (int x = 0; x < WorldGrid.CellsPerSide; x++)
                {
                    var cell = new Vector2Int(x, y);
                    Assert.AreEqual(cell, WorldGrid.CellAt(WorldGrid.OriginOf(cell)));
                    Assert.AreEqual(cell, WorldGrid.CellAt(WorldGrid.CenterOf(cell)));
                    Assert.IsTrue(names.Add(WorldGrid.SceneNameOf(cell)));
                }
        }

        [Test]
        public void Neighbours_InsideWorld_AreTheEightAround()
        {
            var neighbours = new List<Vector2Int> { new(9, 9) }; // reste d'un appel précédent
            WorldGrid.GetNeighbours(new Vector2Int(3, 3), neighbours);
            CollectionAssert.AreEqual(new Vector2Int[]
            {
                new(2, 2), new(3, 2), new(4, 2), new(2, 3), new(4, 3), new(2, 4), new(3, 4), new(4, 4),
            }, neighbours);
        }

        [TestCase(0, 0, 3)]
        [TestCase(31, 31, 3)]
        [TestCase(0, 12, 5)]
        [TestCase(12, 31, 5)]
        public void Neighbours_AtWorldEdge_StayInside(int x, int y, int expected)
        {
            var neighbours = new List<Vector2Int>();
            WorldGrid.GetNeighbours(new Vector2Int(x, y), neighbours);
            Assert.AreEqual(expected, neighbours.Count);
            Assert.IsTrue(neighbours.TrueForAll(WorldGrid.Contains));
        }

        [Test]
        public void SceneName_IsCellXY()
        {
            Assert.AreEqual("Cell_0_7", WorldGrid.SceneNameOf(new Vector2Int(0, 7)));
            Assert.AreEqual("Cell_31_4", WorldGrid.SceneNameOf(new Vector2Int(31, 4)));
        }

        [Test]
        public void SceneName_OutsideWorld_Throws() =>
            Assert.Throws<ArgumentOutOfRangeException>(() => WorldGrid.SceneNameOf(new Vector2Int(32, 0)));
    }
}
