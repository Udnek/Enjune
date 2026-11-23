using Enjune.Ecs;
using Enjune.Ecs.EcsType;
using Minecraft2.Ecs.Component;
using Minecraft2.Ecs.System.Misc;

namespace Minecraft2.Ecs.System.Chunks;

public class ChunkUnloadSystem : AppSystem
{
    private Query<ChunkComponent> _query = null!;
    private World _world = null!;

    public override void OnInit(World world)
    {
        _query = new QueryBuilder(world)
            .Excluding<ToBeRemovedRequest>()
            .Retrieve<ChunkComponent>();
        _world = world;
    }
    
    public override void OnUpdate()
    {
        var chunkWorld = App.ChunkWorld;
        _query.ForEach((entity, ref chunkComp) =>
        {
            if (!chunkComp.Chunk.ToBeUnloaded) return;
            chunkWorld.Unload(chunkComp.Chunk.Position);
            _world.AddEntityComponent(entity, new ToBeRemovedRequest());
        });
    }
}