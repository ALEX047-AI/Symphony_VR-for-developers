// Минимальная замена NUnit для запуска тех же тестов без .NET SDK (scripts/test-local.ps1).
// Основной прогон с настоящим NUnit выполняется в GitHub Actions и в Unity Test Runner.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace NUnit.Framework
{
    [AttributeUsage(AttributeTargets.Method)] public sealed class TestAttribute : Attribute { }
    [AttributeUsage(AttributeTargets.Method)] public sealed class SetUpAttribute : Attribute { }
    [AttributeUsage(AttributeTargets.Method)] public sealed class TearDownAttribute : Attribute { }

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
        public static void AreEqual(object expected, object actual, string message) => Check(Equals(expected, actual), message + ": ожидалось " + expected + ", получено " + actual);
        public static void AreEqual(double expected, double actual, double delta) => Check(Math.Abs(expected - actual) <= delta, "ожидалось " + expected + " ± " + delta + ", получено " + actual);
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
        private static void Each<T>(object fixture) where T : Attribute
        {
            foreach (MethodInfo m in fixture.GetType().GetMethods()) if (m.GetCustomAttribute<T>() != null) m.Invoke(fixture, null);
        }

        public static int Run()
        {
            int passed = 0, failed = 0;
            // Проверки независимы, поэтому выполняются на нескольких ядрах.
            var methods = Assembly.GetExecutingAssembly().GetTypes().OrderBy(t => t.FullName).SelectMany(t => t.GetMethods().Select(m => (Type: t, Method: m))).ToList();
            System.Threading.Tasks.Parallel.ForEach(methods, new System.Threading.Tasks.ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount - 2) }, pair =>
                {
                    (Type type, MethodInfo m) = pair;
                    List<object[]> cases = m.GetCustomAttributes<TestCaseAttribute>().Select(a => a.Arguments).ToList();
                    if (m.GetCustomAttribute<TestAttribute>() != null) cases.Add(new object[0]);
                    foreach (object[] args in cases)
                    {
                        string name = type.Name + "." + m.Name + "(" + string.Join(", ", args) + ")";
                        object fixture = Activator.CreateInstance(type);
                        try
                        {
                            Each<SetUpAttribute>(fixture);
                            try { m.Invoke(fixture, args); } finally { Each<TearDownAttribute>(fixture); }
                            System.Threading.Interlocked.Increment(ref passed);
                        }
                        catch (TargetInvocationException ex) { System.Threading.Interlocked.Increment(ref failed); Console.WriteLine("ПРОВАЛ " + name + ": " + ex.InnerException); }
                    }
                });
            Console.WriteLine("Пройдено: " + passed + ", провалено: " + failed);
            return failed == 0 ? 0 : 1;
        }
    }
}
