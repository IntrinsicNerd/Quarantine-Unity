using System.Collections;
using System.ComponentModel;
using System.Reflection;

namespace Quarantine.Explorer;

/// <summary>Read-only PropertyGrid view of any object: public properties AND public fields (PropertyGrid alone shows
/// only properties), nested objects and lists expandable, byte[] as a hex preview.</summary>
[TypeConverter(typeof(ExpandableObjectConverter))]
sealed class ObjectView : CustomTypeDescriptor
{
    const int MaxListItems = 256;
    public object Target { get; }
    public ObjectView(object target) { Target = target; }

    public override string ToString()
    {
        if (Target is ICollection c) return $"{Target.GetType().Name} (Count = {c.Count})";
        string s = Target.ToString() ?? "";
        return s == Target.GetType().FullName ? Target.GetType().Name : s;
    }

    public override object GetPropertyOwner(PropertyDescriptor? pd) => this;
    public override PropertyDescriptorCollection GetProperties() => GetProperties(null);

    public override PropertyDescriptorCollection GetProperties(Attribute[]? attributes)
    {
        var list = new List<PropertyDescriptor>();
        if (Target is IEnumerable e && Target is not string)
        {
            int i = 0;
            foreach (var item in e)
            {
                if (i == MaxListItems) { list.Add(new Member($"[{i}…]", typeof(string), _ => "(more items not shown)")); break; }
                object? captured = item;
                list.Add(new Member($"[{i}]", item?.GetType() ?? typeof(object), _ => captured));
                i++;
            }
        }
        else
        {
            var t = Target.GetType();
            foreach (var p in t.GetProperties(BindingFlags.Public | BindingFlags.Instance))
                if (p.GetIndexParameters().Length == 0 && p.CanRead)
                    list.Add(new Member(p.Name, p.PropertyType, o => p.GetValue(o)));
            foreach (var f in t.GetFields(BindingFlags.Public | BindingFlags.Instance))
                list.Add(new Member(f.Name, f.FieldType, o => f.GetValue(o)));
        }
        return new PropertyDescriptorCollection(list.ToArray(), true);
    }

    static bool IsSimple(Type t) => t.IsPrimitive || t.IsEnum || t == typeof(string) || t == typeof(decimal);

    /// <summary>What the grid shows for a value: simple values as-is, byte[] as a hex string, everything else wrapped.</summary>
    static object? Present(object? v)
    {
        if (v == null || IsSimple(v.GetType())) return v;
        if (v is byte[] b)
            return $"{b.Length} bytes: " + BitConverter.ToString(b, 0, Math.Min(b.Length, 32)).Replace('-', ' ') + (b.Length > 32 ? " …" : "");
        return new ObjectView(v);
    }

    sealed class Member : PropertyDescriptor
    {
        readonly Type type;
        readonly Func<object, object?> get;
        public Member(string name, Type declared, Func<object, object?> get) : base(name, null)
        {
            this.get = get;
            type = IsSimple(declared) ? declared : declared == typeof(byte[]) ? typeof(string) : typeof(ObjectView);
        }
        public override Type ComponentType => typeof(ObjectView);
        public override bool IsReadOnly => true;
        public override Type PropertyType => type;
        public override object? GetValue(object? component)
        {
            try
            {
                var v = Present(get(((ObjectView)component!).Target));
                // A field typed object/interface may hold a simple value; the grid needs the declared kind to match.
                return type == typeof(ObjectView) && v is not ObjectView && v != null ? new ObjectView(v) : v;
            }
            catch (Exception e) { return type == typeof(string) ? "! " + (e.InnerException ?? e).Message : null; }
        }
        public override bool CanResetValue(object component) => false;
        public override void ResetValue(object component) { }
        public override void SetValue(object? component, object? value) { }
        public override bool ShouldSerializeValue(object component) => false;
    }
}
