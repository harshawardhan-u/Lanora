using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Web.Script.Serialization;

namespace Lanora {
  // A small, forgiving JSON object: missing or wrong values read as empty instead of crashing.
  public sealed class J : Dictionary<string, object> {
    public J() { }
    public J(string type) { this["t"] = type; }
    public J(IDictionary<string, object> from) : base(from) { }
    public J With(string key, object value) { this[key] = value; return this; }

    static JavaScriptSerializer Tool() { return new JavaScriptSerializer { MaxJsonLength = 8 << 20, RecursionLimit = 24 }; }
    public static J Parse(string text) {
      try { var d = Tool().DeserializeObject(text) as IDictionary<string, object>; return d == null ? new J() : new J(d); } catch (Exception) { return new J(); }
    }
    public override string ToString() { return Tool().Serialize(this); }

    public string S(string key, string or = "") { object v; return TryGetValue(key, out v) && v is string ? (string)v : or; }
    public bool B(string key) { object v; return TryGetValue(key, out v) && v is bool && (bool)v; }
    public double N(string key, double or = 0) {
      object v;
      if (!TryGetValue(key, out v) || v == null || v is string || v is bool || !(v is IConvertible)) return or;
      double d = Convert.ToDouble(v, CultureInfo.InvariantCulture);
      return double.IsNaN(d) || double.IsInfinity(d) ? or : d;
    }
    public int I(string key, int or = 0) { return (int)Math.Max(int.MinValue, Math.Min(int.MaxValue, N(key, or))); }
    public long L(string key) { return (long)N(key); }
    public J O(string key) { object v; return TryGetValue(key, out v) && v is IDictionary<string, object> ? (v as J ?? new J((IDictionary<string, object>)v)) : new J(); }
    public List<J> A(string key) {
      object v; TryGetValue(key, out v); var list = v as IEnumerable;
      return list == null || v is string ? new List<J>() : list.Cast<object>().OfType<IDictionary<string, object>>().Select(d => d as J ?? new J(d)).ToList();
    }
    public List<string> Strings(string key) { object v; TryGetValue(key, out v); var list = v as IEnumerable; return list == null || v is string ? new List<string>() : list.Cast<object>().OfType<string>().ToList(); }
  }
}
