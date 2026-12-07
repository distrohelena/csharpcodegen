using cs2.cpp.tests.TestHelpers;

namespace cs2.cpp.tests;

/// <summary>Executes compound property assignments to verify accessor and receiver semantics.</summary>
public sealed class CPPPropertyCompoundAssignmentTests {
    /// <summary>Uses intermediate getters when assigning through inherited reference-valued properties.</summary>
    [Fact]
    public void ChainedPropertyReceiversExecuteGetters() {
        var output = CPPCompileValidationRegressionTests.RunConversion("""
            public class State {
                public int Stored;
                public int Value { get { return Stored; } set { Stored = value; } }
            }
            public class OwnerBase {
                public State Item;
                public int Reads;
                public State Current { get { Reads++; return Item; } }
            }
            public class Owner : OwnerBase {
                public Owner Other;
                public void Apply() {
                    Current.Value = 7;
                    Current.Value += 4;
                    Current.Stored = 13;
                    Other.Current.Value = 19;
                }
            }
            """);
        CPPGeneratedProgramResult result = new CPPGeneratedProgramRunner(output.OutputPath).Run("""
            State first, second;
            Owner owner, other;
            owner.Item = &first; other.Item = &second; owner.Other = &other;
            owner.Apply();
            if (first.Stored != 13 || second.Stored != 19) return 1;
            if (owner.Reads != 3 || other.Reads != 1) return 2;
            """);
        Assert.True(result.CompilerExitCode == 0, result.CompilerOutput);
        Assert.True(result.ProgramExitCode == 0, result.ProgramOutput + " exit=" + result.ProgramExitCode);
    }

    /// <summary>Preserves overloaded values, one receiver evaluation, accessor order and the expression result.</summary>
    [Fact]
    public void CompoundPropertiesExecuteAccessorsInOrder() {
        var output = CPPCompileValidationRegressionTests.RunConversion("""
            public struct OffsetVector {
                public int X;
                public static OffsetVector operator +(OffsetVector a, OffsetVector b) {
                    OffsetVector result = new OffsetVector(); result.X = a.X + b.X; return result;
                }
            }
            public class Fixture {
                public Fixture Other;
                public int SwitchReceiver() { Other = null; return 3; }
                public int ApplyOther() { return Other.Value += SwitchReceiver(); }
                public int Trace;
                public int Stored;
                public OffsetVector Position;
                public int Value {
                    get { Trace = Trace * 10 + 2; return Stored; }
                    set { Trace = Trace * 10 + 4; Stored = value; }
                }
                public OffsetVector LocalPosition { get { return Position; } set { Position = value; } }
                public Fixture Receiver() { Trace = Trace * 10 + 1; return this; }
                public int Right() { Trace = Trace * 10 + 3; return 7; }
                public int Apply() { return Receiver().Value += Right(); }
                public void Move(OffsetVector delta) { Receiver().LocalPosition += delta; }
                public static int Global { get; set; }
                public static int ChangeGlobal() { return Global *= 3; }
            }
            """);
        CPPGeneratedProgramResult result = new CPPGeneratedProgramRunner(output.OutputPath).Run("""
            Fixture fixture;
            fixture.Stored = 5;
            if (fixture.Apply() != 12 || fixture.Stored != 12 || fixture.Trace != 1234) return 1;
            OffsetVector delta; delta.X = 9;
            fixture.Position.X = 2;
            fixture.Trace = 0;
            fixture.Move(delta);
            if (fixture.Position.X != 11 || fixture.Trace != 1) return 2;
            Fixture other; other.Stored = 8;
            fixture.Other = &other;
            if (fixture.ApplyOther() != 11 || other.Stored != 11 || fixture.Other != nullptr) return 4;
            Fixture::set_Global(4);
            if (Fixture::ChangeGlobal() != 12 || Fixture::get_Global() != 12) return 3;
            """);
        Assert.True(result.CompilerExitCode == 0, result.CompilerOutput);
        Assert.True(result.ProgramExitCode == 0, result.ProgramOutput + " exit=" + result.ProgramExitCode);
    }
}
