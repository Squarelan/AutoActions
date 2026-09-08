using System.Reflection;
using System.Reflection.Emit;

namespace AutoActions.RegressionTests;

internal readonly record struct DeviceInstruction(int Offset, OpCode Code, object? Operand);

internal static class DeviceIl
{
    private static readonly Dictionary<short, OpCode> Codes = typeof(OpCodes)
        .GetFields(BindingFlags.Public | BindingFlags.Static)
        .Where(field => field.FieldType == typeof(OpCode))
        .Select(field => (OpCode)field.GetValue(null)!)
        .ToDictionary(code => code.Value);

    internal static List<DeviceInstruction> Read(MethodInfo method)
    {
        byte[] bytes = method.GetMethodBody()?.GetILAsByteArray()
            ?? throw new InvalidOperationException($"No production IL for {method.Name}.");
        var result = new List<DeviceInstruction>();
        int position = 0;
        while (position < bytes.Length)
        {
            int offset = position;
            short value = bytes[position++];
            if (value == 0xfe) value = unchecked((short)(0xfe00 | bytes[position++]));
            OpCode code = Codes[value];
            object? operand;
            switch (code.OperandType)
            {
                case OperandType.InlineNone: operand = null; break;
                case OperandType.ShortInlineI: operand = (int)unchecked((sbyte)bytes[position++]); break;
                case OperandType.ShortInlineVar: operand = (int)bytes[position++]; break;
                case OperandType.InlineVar:
                    operand = (int)BitConverter.ToUInt16(bytes, position); position += 2; break;
                case OperandType.ShortInlineBrTarget:
                    int shortDelta = unchecked((sbyte)bytes[position++]);
                    operand = position + shortDelta; break;
                case OperandType.InlineBrTarget:
                    int delta = ReadInt(); operand = position + delta; break;
                case OperandType.InlineMethod:
                    operand = method.Module.ResolveMethod(ReadInt(), method.DeclaringType?.GetGenericArguments(), method.GetGenericArguments());
                    break;
                case OperandType.InlineSwitch:
                    int count = ReadInt();
                    int end = position + count * 4;
                    var targets = new int[count];
                    for (int i = 0; i < count; i++) targets[i] = end + ReadInt();
                    operand = targets; break;
                case OperandType.InlineI8:
                    operand = BitConverter.ToInt64(bytes, position); position += 8; break;
                case OperandType.InlineR:
                    operand = BitConverter.ToDouble(bytes, position); position += 8; break;
                case OperandType.ShortInlineR:
                    operand = BitConverter.ToSingle(bytes, position); position += 4; break;
                case OperandType.InlineI:
                case OperandType.InlineField:
                case OperandType.InlineSig:
                case OperandType.InlineString:
                case OperandType.InlineTok:
                case OperandType.InlineType:
                    operand = ReadInt(); break;
                default: throw new InvalidOperationException($"Unsupported operand {code.OperandType}.");
            }
            result.Add(new DeviceInstruction(offset, code, operand));
        }
        return result;

        int ReadInt()
        {
            int value = BitConverter.ToInt32(bytes, position);
            position += 4;
            return value;
        }
    }

    internal static bool TryInteger(DeviceInstruction instruction, out int value)
    {
        string name = instruction.Code.Name!;
        value = 0;
        if (name is "ldc.i4" or "ldc.i4.s") { value = (int)instruction.Operand!; return true; }
        if (name == "ldc.i4.m1") { value = -1; return true; }
        if (name.Length == 8 && name.StartsWith("ldc.i4.") && name[^1] is >= '0' and <= '8')
        { value = name[^1] - '0'; return true; }
        return false;
    }

    // Walk compiled production guards with a substituted native return value.
    // Calls are inspected as metadata only: no P/Invoke, COM, or device instance is executed.
    internal static void AssertFailureThrows(MethodInfo method, string api, int failure) =>
        AssertCompletion(method, api, failure, true);

    internal static void AssertSuccessReturns(MethodInfo method, string api, int result) =>
        AssertCompletion(method, api, result, false);

    private static void AssertCompletion(MethodInfo method, string api, int failure, bool expectFailure)
    {
        var instructions = Read(method);
        int call = instructions.FindIndex(item => item.Operand is MethodBase target && IsNative(target) && target.Name == api);
        Check.True(call >= 0, $"Production boundary no longer calls {api}; update the boundary test.");
        Check.Equal(0, method.GetMethodBody()!.ExceptionHandlingClauses.Count,
            "The guard walker requires an uncaught native failure boundary.");
        var offsets = instructions.Select((item, index) => (item.Offset, index)).ToDictionary(item => item.Offset, item => item.index);
        var stack = new Stack<int?>();
        var locals = new Dictionary<int, int?>();
        stack.Push(failure);
        int pc = call + 1;
        for (int steps = 0; steps < instructions.Count * 8 && pc < instructions.Count; steps++)
        {
            DeviceInstruction item = instructions[pc++];
            string name = item.Code.Name!;
            if (TryInteger(item, out int constant)) { stack.Push(constant); continue; }
            if (name.StartsWith("stloc")) { locals[Local(item)] = stack.Pop(); continue; }
            if (name.StartsWith("ldloc") && !name.StartsWith("ldloca"))
            { stack.Push(locals.GetValueOrDefault(Local(item))); continue; }
            if (name.StartsWith("ldarg") || name.StartsWith("ldloca") || name is "ldstr" or "ldnull" or "ldsfld")
            { stack.Push(null); continue; }
            switch (name)
            {
                case "nop": break;
                case "dup": stack.Push(stack.Peek()); break;
                case "pop": stack.Pop(); break;
                case "throw": case "rethrow":
                    Check.True(expectFailure, $"{api} success ({failure}) unexpectedly throws.");
                    return;
                case "ret":
                    Check.False(expectFailure, $"{api} failure ({failure}) reaches a normal return without being reported.");
                    return;
                case "br": case "br.s": case "leave": case "leave.s":
                    pc = offsets[(int)item.Operand!]; break;
                case "brfalse": case "brfalse.s": case "brtrue": case "brtrue.s":
                    int condition = Known(stack.Pop());
                    if ((condition != 0) == name.StartsWith("brtrue")) pc = offsets[(int)item.Operand!];
                    break;
                case "beq": case "beq.s": case "bne.un": case "bne.un.s":
                    int rightBranch = Known(stack.Pop());
                    int leftBranch = Known(stack.Pop());
                    if ((leftBranch == rightBranch) == name.StartsWith("beq")) pc = offsets[(int)item.Operand!];
                    break;
                case "ceq": case "cgt": case "cgt.un": case "clt": case "clt.un":
                    int right = Known(stack.Pop());
                    int left = Known(stack.Pop());
                    bool comparison = name switch
                    {
                        "ceq" => left == right,
                        "cgt" => left > right,
                        "clt" => left < right,
                        "cgt.un" => unchecked((uint)left) > unchecked((uint)right),
                        _ => unchecked((uint)left) < unchecked((uint)right)
                    };
                    stack.Push(comparison ? 1 : 0); break;
                case "call": case "callvirt": case "newobj":
                    var target = (MethodBase)item.Operand!;
                    Check.False(IsNative(target), $"{api} failure continues to {target.Name} instead of being reported.");
                    int arguments = target.GetParameters().Length + (name != "newobj" && !target.IsStatic ? 1 : 0);
                    for (int i = 0; i < arguments; i++) stack.Pop();
                    if (name == "newobj" || target is MethodInfo called && called.ReturnType != typeof(void)) stack.Push(null);
                    break;
                case "ldfld": stack.Pop(); stack.Push(null); break;
                case "stfld": stack.Pop(); stack.Pop(); break;
                case "initobj": stack.Pop(); break;
                case "box": case "castclass": case "unbox.any": case "conv.i4": case "conv.u4":
                case "constrained.": case "readonly.": case "volatile.": case "tail.":
                    break;
                default:
                    throw new InvalidOperationException($"Guard analysis needs support for {name} at IL_{item.Offset:x4}; no native call was executed.");
            }
        }
        throw new InvalidOperationException($"{api} failure did not reach a reporting throw.");

        static int Local(DeviceInstruction instruction) => instruction.Operand is int index ? index : instruction.Code.Name![^1] - '0';
        static int Known(int? value) => value ?? throw new InvalidOperationException("Guard depends on an unknown value; no native call was executed.");
    }

    private static bool IsNative(MethodBase method) => method.DeclaringType?.FullName == "AutoActions.Displays.NativeMethods";
}
