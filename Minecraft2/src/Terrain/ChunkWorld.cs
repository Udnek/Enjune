using System.Diagnostics.CodeAnalysis;
using Enjune.Ecs.EcsType;
using Enjune.Logger;
using Enjune.Misc;
using Minecraft2.Block;
using Minecraft2.Ecs.Component;

namespace Minecraft2.Terrain;

[LogParams(logCallingMethod:true)]
public class ChunkWorld
{
    private readonly Dictionary<ChunkPos, (Entity Entity, Chunk Chunk)> _loadedChunks = [];
    private const int MaxQueueSize = 10;
    private readonly HashSet<ChunkPos> _queuedForGeneration = new(MaxQueueSize);
    private readonly App _app;

    public ChunkWorld(App app) => _app = app;

    /// <summary>
    /// Queses chunk for loading if not already. Returns false if queue is full, true otherwise
    /// </summary>
    public bool QueueLoading(ChunkPos chunkPos)
    {
        // already loaded
        if (_loadedChunks.TryGetValue(chunkPos, out var alreadyLoaded))
        {
            alreadyLoaded.Chunk.ToBeUnloaded = false;
            return true;
        }
        
        // already queued
        if (IsQueued(chunkPos))
            return false;
        
        // queue is too long
        if (_queuedForGeneration.Count >= MaxQueueSize)
            return true;
        
        var chunk = new Chunk(chunkPos, new PaletteChunkLayer<BlockState>(chunkPos, _app.Blocks.Air.DefaultState));
        _queuedForGeneration.Add(chunkPos);
        _app.TerrainGenerator.Enqueue(chunkPos, chunk);
        return true;
    }

    public void Unload(ChunkPos chunkPos)
    {
        if (_loadedChunks.Remove(chunkPos, out var loaded))
        {
            var chunkComp = _app.World.GetEntityComponent<ChunkComponent>(loaded.Entity);
            if (chunkComp is null)
            {
                Logger.Warn(this, $"Chunk {chunkPos} doesn't have {Logger.GetTypeName<ChunkComponent>()}");
                return;
            }
            _app.World.RemoveEntityComponent<ChunkComponent>(loaded.Entity);
            //_app.ChunkPool.Recycle(chunkComp.Value.Chunk);
            Logger.Debug(this, $"Unloading {chunkPos} {loaded}");
        }
        else if (_queuedForGeneration.Remove(chunkPos))
        {
            _app.TerrainGenerator.EnqueueJobCancel(chunkPos);
            Logger.Debug(this, $"Dequeuing generation of {chunkPos}");
        }
        else
            Logger.Warn(this, $"Trying to unloaded {chunkPos}, but already unloaded");
    }

    /// <summary>
    /// Pull all generated chunks from TerrainGenerator
    /// </summary>
    public void PullFromGenerator()
    {
        // done
        while (_app.TerrainGenerator.TryDequeueDone(out var pos, out var chunk))
        {
            if (!_queuedForGeneration.Remove(pos))
            {
                Logger.Warn(this, $"Got chunk that was not queued: {pos}");
                return;
            }
            
            var entity = _app.World.AddEntity(new Entity.Assembly()
                .AddComponent(new ChunkComponent { Chunk = chunk }));
            _loadedChunks[pos] = (entity, chunk);
        }
        // cancelled
        while (_app.TerrainGenerator.TryDequeueCancelled(out var pos, out var chunk))
        {
            
        }
    }

    public bool IsQueued(ChunkPos chunkPos) => _queuedForGeneration.Contains(chunkPos);

    public bool IsLoaded(ChunkPos chunkPos) => _loadedChunks.ContainsKey(chunkPos);

    public bool TryGetChunkEntity(ChunkPos chunkPos, [MaybeNullWhen(false)] out Entity chunkEntity)
    {
        bool has = _loadedChunks.TryGetValue(chunkPos, out var loaded);
        chunkEntity = loaded.Entity;
        return has;
    }

    public bool TryGetChunk(ChunkPos chunkPos, [MaybeNullWhen(false)] out Chunk chunk)
    {
        if (!TryGetChunkEntity(chunkPos, out var entity))
        {
            chunk = null;
            return false;
        }

        var chunkComponent = _app.World.GetEntityComponent<ChunkComponent>(entity);
        if (chunkComponent is null)
        {
            Logger.Warn(this, $"Chunk entity {chunkPos} doesn't have {Logger.GetTypeName<ChunkComponent>()}!");
            chunk = null;
            return false;
        }
        
        chunk = chunkComponent.Value.Chunk;
        return true;
    }
    
    public bool TryTraceBlock(Vector3 absRayOrigin, Vector3 dir, float maxDistance, 
        [MaybeNullWhen(false)] out BlockPos globalBlockPos,
        [MaybeNullWhen(false)] out BlockState? hitBlockState,
        [MaybeNullWhen(false)] out Chunk hitChunk,
        out BlockFace? hitBlockFace)
    {
        hitBlockState = null;
        globalBlockPos = default;
        hitBlockFace = null;
        hitChunk = null;
        
        if (dir.LengthSquared == 0)
        {
            Logger.Error(this, "given direction is 0");
            return false;
        }

        if (maxDistance <= 0)
            return false;
        
        if (!TryGetChunk(Chunk.ToChunkPos(absRayOrigin), out var chunk))
            return false;
        
        var absBlockOrigin = Chunk.ToGlobalBlockPos(absRayOrigin);
        var block = chunk.BlockLayer.GetByGlobal(absBlockOrigin);
        if (block.Type.Collision != null && block.Type.Collision.Value.ContainsPoint(absRayOrigin - absBlockOrigin))
        {
            hitBlockState = block;
            globalBlockPos = absBlockOrigin;
            hitChunk = chunk;
            return true;
        }
        
        var absBlockPos = absBlockOrigin;
        for (int i = 0; i < maxDistance; i++)
        {
            MathUtils.RayAABBIntersectionNearFar(absRayOrigin, dir,
                absBlockPos,
                absBlockPos + Vector3.One,
                out _, out var far);

            var stepDir = BlockPos.Zero;
            if (far.X < far.Y && far.X < far.Z)      // x is min
                stepDir.X = Math.Sign(dir.X);
            else if (far.Y < far.X && far.Y < far.Z) // y is min
                stepDir.Y = Math.Sign(dir.Y);
            else                                     // z is min
                stepDir.Z = Math.Sign(dir.Z);

            absBlockPos += stepDir;
            
            if (!chunk.ContainsGlobalBlockPos(absBlockPos)) // we are beyond current chunk
            {
                if (!TryGetChunk(Chunk.ToChunkPos(absBlockPos), out chunk))
                    return false;
            }

            block = chunk.BlockLayer.GetByGlobal(absBlockPos);
            if (block.Type.Collision == null) continue;
            var collision = block.Type.Collision.Value;
            if (!MathUtils.RayEntersAABB(
                    absRayOrigin, dir, absBlockPos + collision.Min, absBlockPos + collision.Max,
                    out var enterPos))
            {
                continue;
            }
            
            if ((enterPos - absBlockOrigin).LengthSquared > maxDistance * maxDistance)
                return false;

            hitBlockFace = BlockFace.FromDirection(stepDir).Opposite();
            globalBlockPos = absBlockPos;
            hitBlockState = block;
            hitChunk = chunk;
            return true;
        }

        return false;
    } 
}