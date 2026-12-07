using cs2.core;
using cs2.ts.util;
using Microsoft.CodeAnalysis;
using System.IO;

namespace cs2.ts {
    /// <summary>
    /// Helper methods for emitting TypeScript function bodies from conversion metadata.
    /// </summary>
    public static class TypeScriptFunction {
        /// <summary>
        /// Renders a function body into a list of lines, optionally writing to a stream.
        /// </summary>
        /// <param name="fn">The conversion function to render.</param>
        /// <param name="conversion">The conversion processor that renders syntax nodes.</param>
        /// <param name="program">The program context used for type mapping.</param>
        /// <param name="cl">The class that owns the function.</param>
        /// <param name="writer">Optional writer that receives the output immediately.</param>
        /// <returns>The rendered lines for the function body.</returns>
        public static List<string> WriteLines(
            this ConversionFunction fn,
            ConversionProcessor conversion,
            ConversionProgram program,
            ConversionClass cl,
            StreamWriter writer = null) {
            try {
                return WriteLinesCore(fn, conversion, program, cl, writer);
            } catch (Exception error) when (error is not OperationCanceledException) {
                SyntaxNode source = fn.RawBlock;
                if (source == null) source = fn.ArrowExpression;
                if (source == null) source = fn.ConstructorInitializer;
                ReportEmissionFailure(error, cl, fn, source, cl.Semantic);
                throw;
            }
        }

        /// <summary>Emits the original member body while the outer boundary preserves failures with their source ownership.</summary>
        static List<string> WriteLinesCore(
            ConversionFunction fn,
            ConversionProcessor conversion,
            ConversionProgram program,
            ConversionClass cl,
            StreamWriter writer) {
            List<string> lines = new List<string>();
            LayerContext context = new TypeScriptLayerContext((TypeScriptProgram)program);

            int start = context.DepthClass;
            int startFn = context.DepthFunction;

            context.AddClass(cl);
            context.AddFunction(new FunctionStack(fn));

            SemanticModel semantic = ResolveFunctionSemanticModel(fn, cl, cl.Semantic);
            if (fn.ArrowExpression != null) {
                conversion.ProcessArrowExpressionClause(semantic, context, fn.ArrowExpression, lines);
            } else if (fn.RawBlock != null) {
                conversion.ProcessBlock(semantic, context, fn.RawBlock, lines);
            }

            context.PopClass(start);
            context.PopFunction(startFn);

            if (writer != null) {
                PrintLines(new TypeScriptOutputWriter(writer), lines);
            }

            return lines;
        }

        /// <summary>Attaches one diagnostic context while preserving the original exception, stack and InnerException; cancellation is never an emission error.</summary>
        /// <param name="error">Original conversion failure being propagated unchanged.</param>
        /// <param name="owner">Current class context when available.</param>
        /// <param name="function">Current member context when available.</param>
        /// <param name="source">Exact failing syntax whose text is never printed as diagnostic data.</param>
        /// <param name="semantic">Actual model used for binding; same-tree compiler errors help distinguish invalid C# from unsupported syntax.</param>
        internal static void ReportEmissionFailure(Exception error, ConversionClass owner, ConversionFunction function, SyntaxNode source, SemanticModel semantic) {
            const string key = "cs2.ts.emission_context";
            if (error is OperationCanceledException || error.Data.Contains(key)) return;
            string context = $"TypeScript emission failure in {owner?.Name}.{function?.Name}";
            if (source != null) {
                var location = source.GetLocation().GetLineSpan();
                context += $" at {location.Path}:{location.StartLinePosition.Line + 1}:{location.StartLinePosition.Character + 1} [{(Microsoft.CodeAnalysis.CSharp.SyntaxKind)source.RawKind}, span {source.Span.Start}+{source.Span.Length}]";
            }
            error.Data[key] = context;
            Console.Error.WriteLine(context);
            if (semantic != null && source != null && semantic.SyntaxTree == source.SyntaxTree) {
                foreach (var diagnostic in semantic.GetDiagnostics().Where(value => value.Severity == DiagnosticSeverity.Error).Take(8))
                    Console.Error.WriteLine("C# binding diagnostic: " + diagnostic);
            }
        }

        /// <summary>Resolves each partial member against its own original tree without accepting nodes from another compilation.</summary>
        /// <param name="function">Member whose original arrow or block supplies the semantic owner.</param>
        /// <param name="owner">Merged class metadata and diagnostic member ownership.</param>
        /// <param name="compilationOwner">The existing owning compilation model, independent of the member's partial file.</param>
        /// <returns>The semantic model for this exact member body, or the class model when no body is emitted.</returns>
        internal static SemanticModel ResolveFunctionSemanticModel(ConversionFunction function, ConversionClass owner, SemanticModel compilationOwner) {
            SyntaxNode source;
            if (function.ArrowExpression != null) source = function.ArrowExpression;
            else if (function.RawBlock != null) source = function.RawBlock;
            else if (function.ConstructorInitializer != null) source = function.ConstructorInitializer;
            else return compilationOwner;
            return ResolveSyntaxSemanticModel(compilationOwner, source, owner.Name + "." + function.Name);
        }

        /// <summary>Resolves original member syntax within the supplied compilation; foreign or missing semantic ownership is an explicit error.</summary>
        /// <param name="compilationOwner">An existing semantic model from the owning compilation.</param>
        /// <param name="source">Original body, initializer or property expression to emit.</param>
        /// <param name="memberName">Diagnostic member context retained on a compilation mismatch.</param>
        /// <returns>The semantic model belonging to this exact source tree.</returns>
        internal static SemanticModel ResolveSyntaxSemanticModel(SemanticModel compilationOwner, SyntaxNode source, string memberName) {
            if (compilationOwner == null || !compilationOwner.Compilation.ContainsSyntaxTree(source.SyntaxTree))
                throw new InvalidOperationException($"Member {memberName} source '{source.SyntaxTree.FilePath}' is outside its owning compilation.");
            if (compilationOwner.SyntaxTree == source.SyntaxTree) return compilationOwner;
            return compilationOwner.Compilation.GetSemanticModel(source.SyntaxTree);
        }

        /// <summary>
        /// Writes already-rendered lines to the output stream.
        /// </summary>
        /// <param name="writer">The writer that receives output.</param>
        /// <param name="lines">The lines to emit.</param>
        public static void PrintLines(TypeScriptOutputWriter writer, List<string> lines) {
            if (writer == null) {
                return;
            }

            writer.WriteLines(lines, string.Empty);
        }

        /// <summary>
        /// Writes already-rendered lines to the output stream.
        /// </summary>
        /// <param name="writer">The writer that receives output.</param>
        /// <param name="lines">The lines to emit.</param>
        public static void PrintLines(StreamWriter writer, List<string> lines) {
            if (writer == null) {
                return;
            }

            PrintLines(new TypeScriptOutputWriter(writer), lines);
        }
    }
}
