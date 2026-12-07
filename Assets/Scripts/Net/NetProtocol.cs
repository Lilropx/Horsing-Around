using System;
using System.Linq;
using System.Reflection;
using System.Text;
using Unity.Netcode;

/// <summary>
/// "Phiên bản giao thức mạng" tự tính từ chính code mạng: tên + kiểu mọi NetworkVariable, các RPC của mọi NetworkBehaviour,
/// các loại tin nhắn NetWorld (Op) và loại vật thể đồng bộ (WorldRegistry.Kind).
/// Đặt vào NetworkConfig.ProtocolVersion: hai bản build khác code mạng (vd 1 máy chưa cập nhật) sẽ bị NGO từ chối kết nối
/// thay vì vào được nhưng đọc lệch dữ liệu (người chơi tàng hình, sai trạng thái...). Không cần nhớ tăng số bằng tay.
/// </summary>
public static class NetProtocol
{
    private static ushort? cached;

    public static ushort Version => cached ??= Compute();

    private static ushort Compute()
    {
        var sb = new StringBuilder();
        Type nb = typeof(NetworkBehaviour);
        Type[] types = typeof(NetProtocol).Assembly.GetTypes()
            .Where(t => nb.IsAssignableFrom(t) && !t.IsAbstract)
            .OrderBy(t => t.FullName, StringComparer.Ordinal).ToArray();
        const BindingFlags all = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        foreach (Type t in types)
        {
            sb.Append(t.FullName).Append('{');
            foreach (FieldInfo f in t.GetFields(all).OrderBy(f => f.Name, StringComparer.Ordinal))
                if (typeof(NetworkVariableBase).IsAssignableFrom(f.FieldType))
                    sb.Append(f.Name).Append(':').Append(f.FieldType.FullName).Append(';');
            foreach (MethodInfo m in t.GetMethods(all).OrderBy(m => m.Name, StringComparer.Ordinal))
            {
                if (!m.GetCustomAttributes(true).Any(a => a.GetType().Name.EndsWith("RpcAttribute"))) continue;
                sb.Append(m.Name).Append('(');
                foreach (ParameterInfo p in m.GetParameters()) sb.Append(p.ParameterType.FullName).Append(',');
                sb.Append(')');
            }
            sb.Append('}');
        }
        Type op = typeof(NetWorld).GetNestedType("Op", BindingFlags.NonPublic | BindingFlags.Public);
        if (op != null) sb.Append(string.Join(",", Enum.GetNames(op)));
        sb.Append(string.Join(",", Enum.GetNames(typeof(WorldRegistry.Kind))));

        // FNV-1a 32 bit, gập về 16 bit (0 để dành cho "chưa đặt")
        uint h = 2166136261;
        foreach (char c in sb.ToString()) { h ^= c; h *= 16777619; }
        ushort v = (ushort)((h >> 16) ^ (h & 0xFFFF));
        return v == 0 ? (ushort)1 : v;
    }
}
