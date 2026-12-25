// Минимальная замена NUnit для запуска тех же тестов без .NET SDK (scripts/test-local.ps1).
// Основной прогон с настоящим NUnit выполняется в GitHub Actions и в Unity Test Runner.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace NUnit.Framework
{
    [AttributeUsage(AttributeTargets.Method)] public sealed class TestAttribute : Attribute { }

    [AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
    public sealed class TestCaseAttribute : Attribute
    {
        public object[] Arguments { get; }
        public TestCaseAttribute(params object[] arguments) { Arguments = arguments; }
    }

    public sealed class AssertionException : Exception { public AssertionException(string m) : base(m) { } }

    public static class Assert
    {
        private static void Check(bool ok, string message) { if (!ok) throw new AssertionException(message); }
        public static void AreEqual(object expected, object actual) => Check(Equals(expected, actual), "ожидалось " + expected + ", получено " + actual);
        public static void IsTrue(bool v, string message = "ожидалось true") => Check(v, message);
        public static void IsFalse(bool v, string message = "ожидалось false") => Check(!v, message);
        public static void IsNull(object v) => Check(v == null, "ожидался null");
        public static void IsNotNull(object v) => Check(v != null, "получен null");
        public static T Throws<T>(Action action) where T : Exception
        {
            try { action(); }
            catch (Exception ex) when (ex.GetType() == typeof(T)) { return (T)ex; }
            catch (Exception ex) { throw new AssertionException("ожидалось " + typeof(T).Name + ", получено " + ex.GetType().Name); }
            throw new AssertionException("исключение " + typeof(T).Name + " не возникло");
        }
    }

    public static class Runner
    {
        public static int Run()
        {
            int passed = 0, failed = 0;
            foreach (Type type in Assembly.GetExecutingAssembly().GetTypes().OrderBy(t => t.FullName))
                foreach (MethodInfo m in type.GetMethods())
                {
                    List<object[]> cases = m.GetCustomAttributes<TestCaseAttribute>().Select(a => a.Arguments).ToList();
                    if (m.GetCustomAttribute<TestAttribute>() != null) cases.Add(new object[0]);
                    foreach (object[] args in cases)
                    {
                        string name = type.Name + "." + m.Name + "(" + string.Join(", ", args) + ")";
                        try { m.Invoke(Activator.CreateInstance(type), args); passed++; }
                        catch (TargetInvocationException ex) { failed++; Console.WriteLine("ПРОВАЛ " + name + ": " + ex.InnerException); }
                    }
                }
            Console.WriteLine("Пройдено: " + passed + ", провалено: " + failed);
            return failed == 0 ? 0 : 1;
        }
    }
}
