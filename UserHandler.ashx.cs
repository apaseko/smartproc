using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Web;

namespace SmartProc
{
    public class UserHandler : IHttpHandler
    {
        private static readonly ConcurrentDictionary<int, User> _users = new ConcurrentDictionary<int, User>(
            new Dictionary<int, User>
            {
                { 1, new User { Id = 1, FirstName = "Алексей", LastName = "Иванов", Age = 28, Email = "ivanov@test.com" } },
                { 2, new User { Id = 2, FirstName = "Мария", LastName = "Петрова", Age = 24, Email = "petrova@test.com" } }
            }
        );

        private static int _nextId = 3;

        public void ProcessRequest(HttpContext context)
        {
            context.Response.ContentType = "application/json; charset=utf-8";
            context.Response.Cache.SetCacheability(HttpCacheability.NoCache);

            string method = context.Request.HttpMethod.ToUpper();
            string action = context.Request.QueryString["action"];

            try
            {
                if (method == "GET")
                {
                    HandleGet(context);
                }
                else if (method == "POST")
                {
                    if (action == "update")
                    {
                        HandlePut(context);
                    }
                    else if (action == "delete")
                    {
                        HandleDelete(context);
                    }
                    else
                    {
                        HandlePost(context);
                    }
                }
                else
                {
                    SendError(context, 405, "Method Not Allowed");
                }
            }
            catch (Exception ex)
            {
                SendError(context, 500, ex.Message);
            }
        }

        private void HandleGet(HttpContext context)
        {
            string idParam = context.Request.QueryString["id"];

            if (!string.IsNullOrEmpty(idParam) && int.TryParse(idParam, out int id))
            {
                if (_users.TryGetValue(id, out User user))
                    SendOk(context, user);
                else
                    SendError(context, 404, "User not found");
            }
            else
            {
                var list = _users.Values.OrderBy(u => u.Id).ToList();
                SendOk(context, new { total = list.Count, users = list });
            }
        }

        private void HandlePost(HttpContext context)
        {
            using (var reader = new StreamReader(context.Request.InputStream, Encoding.UTF8))
            {
                string body = reader.ReadToEnd();
                var user = Deserialize<User>(body);

                if (string.IsNullOrWhiteSpace(user.FirstName) || string.IsNullOrWhiteSpace(user.LastName) || string.IsNullOrWhiteSpace(user.Email))
                {
                    SendError(context, 400, "First Name, Last Name, and Email are required");
                    return;
                }

                if (user.Age <= 0 || user.Age > 120)
                {
                    SendError(context, 400, "Age must be between 1 and 120");
                    return;
                }

                if (_users.Values.Any(u => u.Email.Equals(user.Email, StringComparison.OrdinalIgnoreCase)))
                {
                    SendError(context, 409, "Email already exists");
                    return;
                }

                user.Id = _nextId++;
                _ = _users.TryAdd(user.Id, user);

                context.Response.StatusCode = 201;
                SendOk(context, user);
            }
        }

        private void HandlePut(HttpContext context)
        {
            string idParam = context.Request.QueryString["id"];

            if (string.IsNullOrEmpty(idParam) || !int.TryParse(idParam, out int id))
            {
                SendError(context, 400, "User ID is required");
                return;
            }

            if (!_users.ContainsKey(id))
            {
                SendError(context, 404, "User not found");
                return;
            }

            using (var reader = new StreamReader(context.Request.InputStream, Encoding.UTF8))
            {
                string body = reader.ReadToEnd();
                var incoming = Deserialize<User>(body);

                var existing = _users[id];

                if (_users.Values.Any(u => u.Id != id && u.Email.Equals(incoming.Email, StringComparison.OrdinalIgnoreCase)))
                {
                    SendError(context, 409, "Email already exists");
                    return;
                }

                existing.FirstName = incoming.FirstName ?? existing.FirstName;
                existing.LastName = incoming.LastName ?? existing.LastName;
                existing.Age = incoming.Age > 0 ? incoming.Age : existing.Age;
                existing.Email = incoming.Email ?? existing.Email;

                _users[id] = existing;
                SendOk(context, existing);
            }
        }

        private void HandleDelete(HttpContext context)
        {
            string idParam = context.Request.QueryString["id"];

            if (string.IsNullOrEmpty(idParam) || !int.TryParse(idParam, out int id))
            {
                SendError(context, 400, "User ID is required");
                return;
            }

            if (_users.TryRemove(id, out _))
            {
                SendOk(context, new { message = "User deleted" });
            }
            else
            {
                SendError(context, 404, "User not found");
            }
        }

        private void SendOk(HttpContext context, object data)
        {
            context.Response.StatusCode = 200;
            WriteJson(context, new { success = true, data });
        }

        private void SendError(HttpContext context, int code, string message)
        {
            context.Response.StatusCode = code;
            WriteJson(context, new { success = false, error = message });
        }

        private void WriteJson(HttpContext context, object obj)
        {
            var json = Serialize(obj);
            context.Response.Write(json);
        }

        private string Serialize(object obj)
        {
            if (obj == null) return "null";
            if (obj is string s) return "\"" + Escape(s) + "\"";
            if (obj is int || obj is long || obj is double || obj is float) return obj.ToString();
            if (obj is bool b) return b ? "true" : "false";
            if (obj is DateTime dt) return "\"" + dt.ToString("yyyy-MM-ddTHH:mm:ssZ") + "\"";

            if (obj is IDictionary dict)
            {
                var dictPairs = dict.Keys.Cast<object>().Select(k =>
                    $"\"{Escape(k.ToString())}\":{Serialize(dict[k])}");
                return "{" + string.Join(",", dictPairs) + "}";
            }

            if (obj is IEnumerable enumObj)
            {
                var items = new List<string>();
                foreach (var item in enumObj)
                {
                    items.Add(Serialize(item));
                }
                return "[" + string.Join(",", items) + "]";
            }

            var type = obj.GetType();
            var props = type.GetProperties();
            var propPairs = props.Select(p =>
            {
                var val = p.GetValue(obj, null);
                return $"\"{p.Name}\":{Serialize(val)}";
            });
            return "{" + string.Join(",", propPairs) + "}";
        }

        private T Deserialize<T>(string json)
        {
            var obj = DeserializeObject(json);
            return ConvertToType<T>(obj);
        }

        private object DeserializeObject(string json)
        {
            json = json.Trim();

            if (json == "null") return null;

            if (json.StartsWith("{") && json.EndsWith("}"))
            {
                var dict = new Dictionary<string, object>();
                var inner = json.Substring(1, json.Length - 2);
                var pairs = SplitTopLevel(inner, ',');

                foreach (var pair in pairs)
                {
                    var colonIdx = pair.IndexOf(':');
                    if (colonIdx < 0) continue;

                    var key = pair.Substring(0, colonIdx).Trim().Trim('"');
                    var val = DeserializeObject(pair.Substring(colonIdx + 1).Trim());
                    dict[key] = val;
                }

                return dict;
            }

            if (json.StartsWith("[") && json.EndsWith("]"))
            {
                var inner = json.Substring(1, json.Length - 2).Trim();
                if (string.IsNullOrEmpty(inner)) return new List<object>();

                var items = SplitTopLevel(inner, ',');
                return items.Select(DeserializeObject).ToList();
            }

            if (json == "true") return true;
            if (json == "false") return false;

            if (json.StartsWith("\"") && json.EndsWith("\""))
                return json.Substring(1, json.Length - 2);

            if (int.TryParse(json, out int i)) return i;
            if (long.TryParse(json, out long l)) return l;
            if (double.TryParse(json, out double d)) return d;

            return json;
        }

        private string[] SplitTopLevel(string input, char separator)
        {
            var result = new List<string>();
            int depth = 0;
            int start = 0;
            bool inString = false;

            for (int i = 0; i < input.Length; i++)
            {
                char c = input[i];

                if (c == '"' && (i == 0 || input[i - 1] != '\\'))
                    inString = !inString;

                if (!inString)
                {
                    if (c == '{' || c == '[') depth++;
                    if (c == '}' || c == ']') depth--;

                    if (c == separator && depth == 0)
                    {
                        result.Add(input.Substring(start, i - start));
                        start = i + 1;
                    }
                }
            }

            if (start < input.Length)
                result.Add(input.Substring(start));

            return result.ToArray();
        }

        private T ConvertToType<T>(object obj)
        {
            if (obj == null) return default(T);

            var type = typeof(T);

            if (type == typeof(string)) return (T)Convert.ChangeType(obj, type);
            if (type == typeof(int)) return (T)Convert.ChangeType(obj, type);
            if (type == typeof(DateTime))
            {
                var s = obj.ToString();
                return (T)Convert.ChangeType(DateTime.Parse(s).ToUniversalTime(), type);
            }

            if (type.IsClass && type != typeof(string))
            {
                var instance = Activator.CreateInstance<T>();

                if (obj is IDictionary dict)
                {
                    foreach (var prop in type.GetProperties())
                    {
                        if (dict.Contains(prop.Name))
                        {
                            var val = dict[prop.Name];
                            var converted = ConvertToType(prop.PropertyType, val);
                            prop.SetValue(instance, converted);
                        }
                    }
                }

                return instance;
            }

            return (T)Convert.ChangeType(obj, type);
        }

        private object ConvertToType(Type targetType, object value)
        {
            if (value == null) return null;

            if (targetType == typeof(string)) return value.ToString();
            if (targetType == typeof(int)) return Convert.ToInt32(value);
            if (targetType == typeof(bool)) return Convert.ToBoolean(value);

            if (targetType == typeof(DateTime))
            {
                var s = value.ToString();
                return DateTime.Parse(s).ToUniversalTime();
            }

            if (targetType.IsClass && targetType != typeof(string))
            {
                var instance = Activator.CreateInstance(targetType);

                if (value is IDictionary dict)
                {
                    foreach (var prop in targetType.GetProperties())
                    {
                        if (dict.Contains(prop.Name))
                        {
                            var val = dict[prop.Name];
                            var converted = ConvertToType(prop.PropertyType, val);
                            prop.SetValue(instance, converted);
                        }
                    }
                }

                return instance;
            }

            return Convert.ChangeType(value, targetType);
        }

        private string Escape(string s)
        {
            if (s == null) return "null";
            return s.Replace("\\", "\\\\")
                    .Replace("\"", "\\\"")
                    .Replace("\n", "\\n")
                    .Replace("\r", "\\r")
                    .Replace("\t", "\\t");
        }

        public bool IsReusable => false;
    }

    public class User
    {
        public int Id { get; set; }
        public string FirstName { get; set; }
        public string LastName { get; set; }
        public int Age { get; set; }
        public string Email { get; set; }
    }
}
