using Enjune.Ecs;
using Enjune.Ecs.EcsType;
using Enjune.Logger;
using Minecraft2.Ecs.Component;
using Minecraft2.Ecs.System.Misc;
using Minecraft2.Misc;
using Minecraft2.Terrain;
using OpenTK.Mathematics;

namespace Minecraft2.Ecs.System.Chunks;

public class ChunkLoadSystem : AppSystem
{
    private Query<Transform, ChunkLoader> _query = null!;
    private int _spiralSize = 1;
    private Vector2i[] _spiral = Utils.GetSpiral(Vector2i.Zero, 1);

    public override void OnInit(World world)
    {
        _query = new QueryBuilder(world)
            .Retrieve<Transform, ChunkLoader>();
    }

    public override void OnUpdate()
    {
        var chunkWorld = App.ChunkWorld;
        _query.ForEach((_, ref transform, ref loader) =>
        {
            var xzRadius = loader.HorizontalChunksRadius;

            var xzSize = xzRadius * 2 + 1;
            if (xzSize > _spiralSize)
            {
                Logger.Debug(this, $"Regenerating spiral: {_spiralSize} -> {xzSize}");
                _spiralSize = xzSize;
                _spiral = Utils.GetSpiral(Vector2i.Zero, _spiralSize);
            }
            
            var yRadius = loader.VerticalChunksRadius;
            var center = Chunk.ToChunkPos(transform.Position);
            var relPos = ChunkPos.Zero;
            foreach (var (x, z) in _spiral)
            {
                relPos.X = x;
                relPos.Z = z;
                // if (relPos.Xz.EuclideanLengthSquared > xzRadius * xzRadius)
                //     continue;
                for (int y = -yRadius; y <= yRadius; y++)
                {
                    relPos.Y = y;
                    chunkWorld.QueueLoading(center + relPos);
                }
            }
        });
        
        // dispatching
        chunkWorld.PushToGenerator();
        // pulling from generator
        chunkWorld.PullFromGenerator();
    }
}