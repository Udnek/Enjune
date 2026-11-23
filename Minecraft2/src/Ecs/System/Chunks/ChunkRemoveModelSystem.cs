using Enjune.Ecs;
using Enjune.Ecs.EcsType;
using Enjune.Misc;
using Minecraft2.Ecs.Component;
using Minecraft2.Ecs.System.Misc;
using Minecraft2.Terrain;

namespace Minecraft2.Ecs.System.Chunks;

public class ChunkRemoveModelSystem : AppSystem
{
    private World _world = null!;
    private Query<ChunkComponent, ChunkGraphicComponent> _query = null!;

    public override void OnInit(World world)
    {
        _world = world;
        _query = new QueryBuilder(world)
            .Retrieve<ChunkComponent, ChunkGraphicComponent>();
    }

    public override void OnUpdate()
    {
        _query.ForEach((entity, ref chunkComp, ref chunkGrx) =>
        {
            if (!chunkComp.Chunk.ToBeUnloaded) return;
            
            // dequeuing from model generation
            if (App.ChunkMeshGenerator.IsEnqueued(chunkGrx.GraphicId))
                App.ChunkMeshGenerator.EnqueueJobCancel(chunkGrx.GraphicId);
            else // or just recycling
                App.ChunkModelPool.Recycle(chunkGrx.Model);
            // clearing and removing api model
            App.GraphicEngine.EnqueueChunkRefit(chunkGrx.GraphicId, null);
            App.GraphicEngine.EnqueueChunkRemoval(chunkGrx.GraphicId);
            
            _world.RemoveEntityComponent<ChunkGraphicComponent>(entity);
        });
        
        // recycling models
        while (App.ChunkMeshGenerator.TryDequeueCancelled(out Guid id, out var job)) 
            App.ChunkModelPool.Recycle(job.Model);
    }
}