using System.Reflection;
using System.Runtime.InteropServices;
using Enjune.Logger;
using Enjune.Misc;

namespace OpenGLApi.Generation;

public abstract class Std
{
    public static readonly Std Std140 = new Std140Impl();
    public static readonly Std Std430 = new Std430Impl();
    
    private readonly Dictionary<Type, Error?> _cached = [];

    protected abstract Error? CheckSize(int structSize, int fieldsTotalSize, int maxAlign);

    public Error? Check<T>() where T : unmanaged
    {
        if (_cached.TryGetValue(typeof(T), out var cachedErr))
            return cachedErr;

        var err = CheckNoCache<T>();
        _cached[typeof(T)] = err;
        return err;
    }

    private Error? CheckNoCache<T>() where T : unmanaged
    {
        var type = typeof(T);
        if (type.IsPrimitive)
            return $"can not use primitive {Logger.GetTypeName(type)}";

        var layout = type.StructLayoutAttribute;
        if (layout is null)
            return $"struct must has {Logger.GetTypeName<StructLayoutAttribute>()}";

        if (layout.Value != LayoutKind.Explicit)
            return $"layoutKind must be {nameof(LayoutKind.Explicit)}, got: {layout.Value}";
        
        if (layout.Size <= 0)
            return $"size must be positive, got {layout.Size}";
        
        // fields
        var fields = type
            .GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            .Select(fi => (fi, fi.GetCustomAttribute<FieldOffsetAttribute>()!.Value))
            // ordering by offset, cause GetFields order is not guaranteed;
            .OrderBy(t => t.Value).ToArray();

        if (fields.Length == 0)
            return "empty struct is prohibited";
        
        int currentOffset = 0;
        int maxAlign = 0;
        foreach (var field in fields)
        {
            var fieldOffset = field.Value;
            var fieldSize = Marshal.SizeOf(field.fi.FieldType);
            var fieldAlign = Alignment(fieldSize);
            currentOffset = Align(currentOffset, fieldAlign);
            
            if (currentOffset != fieldOffset)
                return $"expected offset for field {field.fi.FieldType} to be {currentOffset}, got: {fieldOffset}";
            
            maxAlign = Math.Max(maxAlign, fieldAlign);
            currentOffset += fieldSize;
        }

        if (layout.Size < currentOffset)
            return $"size is to small to fit, must be at least {currentOffset}, got {layout.Size}";
        
        var sizeErr = CheckSize(layout.Size, currentOffset, maxAlign);
        return sizeErr;
    }

    private static int Align(int offset, int alignment)
    {
        if (offset % alignment == 0) return offset;
        return (offset / alignment + 1) * alignment;
    }
    
    private static int Alignment(int size)
    {
        return size switch {
            <= 4 => 4,
            <= 8 => 8,
            _ => 16
        };
    }
    
    private static int CeilDiv(int num, int denom) => (num + denom - 1) / denom;

    private sealed class Std430Impl : Std
    {
        protected override Error? CheckSize(int structSize, int fieldsTotalSize, int maxAlign)
        {
            if (structSize % maxAlign != 0)
                return $"size % maxAlign must be 0, got size={structSize}, maxAlign={maxAlign}";

            var shouldBeSize = CeilDiv(fieldsTotalSize, maxAlign) * maxAlign;
            if (shouldBeSize != structSize)
                return $"size must be {shouldBeSize}, got size={structSize}";
            
            return null;
        }
    }

    private sealed class Std140Impl : Std
    {
        protected override Error? CheckSize(int structSize, int fieldsTotalSize, int maxAlign)
        {
            if (structSize % 16 != 0) 
                return $"size % 16 must be 0, got size={structSize}";
            var shouldBeSize = CeilDiv(fieldsTotalSize, 16) * 16;
            if (shouldBeSize != structSize)
                return $"size must be {shouldBeSize}, got size={structSize}";
            return null;
        }
    }
}