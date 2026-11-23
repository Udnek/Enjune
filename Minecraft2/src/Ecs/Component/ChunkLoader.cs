using Enjune.Data.Codec;
using Enjune.Ecs.Component;
using Enjune.Misc;
using Enjune.Registering;
using Minecraft2.Terrain;
using Utils = Minecraft2.Misc.Utils;

namespace Minecraft2.Ecs.Component;

public struct ChunkLoader() : IComponent
{
    public static readonly MapCodec<ChunkLoader> Codec = Codecs
        .ForEmptyConstructor(() => new ChunkLoader())
        .ForField("horizontal_blocks_radius", i => i.HorizontalBlocksRadius, (ref i, v) => i.HorizontalBlocksRadius = v, Codecs.Int)
        .ForField("vertical_blocks_radius", i => i.VerticalBlocksRadius, (ref i, v) => i.VerticalBlocksRadius = v, Codecs.Int).Build();

    private int _horizontalBlocksRadius;
    private int _verticalBlocksRadius;
    private int _horizontalChunkRadius;
    private int _verticalChunkRadius;
    
    public int HorizontalChunksRadius
    {
        get => _horizontalChunkRadius;
        set
        {
            _horizontalChunkRadius = value;
            _horizontalBlocksRadius = value * Chunk.Size.X;
        }
    }

    public int VerticalChunksRadius
    {
        get => _verticalChunkRadius;
        set
        {
            _verticalChunkRadius = value;
            _verticalBlocksRadius = value * Chunk.Size.Y;
        }
    }

    public int HorizontalBlocksRadius
    {
        get => _horizontalBlocksRadius;
        set
        {
            _horizontalChunkRadius = Utils.CeilDiv(value, Chunk.Size.X);
            _horizontalBlocksRadius = value;
        }
    }

    public int VerticalBlocksRadius
    {
        get => _verticalBlocksRadius;
        set
        {
            _verticalChunkRadius = Utils.CeilDiv(value, Chunk.Size.Y);
            _verticalBlocksRadius = value;
        }
    }

    public Identifier Id() => Identifier.Of(Program.Assembly, "chunk_loader");
}