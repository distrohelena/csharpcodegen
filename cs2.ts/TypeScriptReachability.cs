using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace cs2.ts {
    /// <summary>Computes the closure of source declarations before the TypeScript backend selects members to emit.</summary>
    public sealed class TypeScriptReachability {
        /// <summary>Declarations indexed by Roslyn documentation identity across project compilations.</summary>
        readonly Dictionary<string, ISymbol> Symbols = new(StringComparer.Ordinal);
        /// <summary>Semantic model for each source tree, including additional parts of partial types.</summary>
        readonly Dictionary<SyntaxTree, SemanticModel> Models = new();
        /// <summary>Virtual slot or interface member to implementations known in this generation.</summary>
        readonly Dictionary<string, HashSet<string>> Dispatch = new();
        /// <summary>Identical late-bound contracts share the first reachable witness.</summary>
        readonly HashSet<string> Observations = new(StringComparer.Ordinal);
        /// <summary>Observers on unknown runtime receivers are applied when a possible receiver type becomes reachable.</summary>
        readonly List<Action<INamedTypeSymbol>> RuntimeObservers = new();
        /// <summary>Browser-facing types whose observable surface has been followed.</summary>
        readonly HashSet<string> Exposed = new(StringComparer.Ordinal);
        /// <summary>Reached members awaiting traversal of their signature, body or initialization.</summary>
        readonly Queue<string> Pending = new();
        /// <summary>Predecessor of each reached declaration. A root records its external source in Reasons.</summary>
        public Dictionary<string,string> Kept { get; } = new(StringComparer.Ordinal);
        /// <summary>Reason for the edge selected as the witness for each retained declaration.</summary>
        public Dictionary<string,string> Reasons { get; } = new(StringComparer.Ordinal);
        /// <summary>Dynamic dispatch or observation sites that retain additional declarations.</summary>
        public Dictionary<string,SortedSet<string>> Dynamic { get; } = new(StringComparer.Ordinal);
        /// <summary>Records an omission only when the class emitter encounters its declaration.</summary>
        readonly SortedSet<string> Omitted = new(StringComparer.Ordinal);
        /// <summary>Declarations actually skipped by final emission. A skipped type includes its body.</summary>
        public IEnumerable<string> OmittedDeclarations => Omitted;

        /// <summary>Records the identity of a member skipped at its normal emission point.</summary>
        internal bool OmitDeclaration(string id) {
            if (ShouldEmit(id)) return false;
            Omitted.Add(id);
            return true;
        }

        /// <summary>Records a skipped class or variable using its original source identity.</summary>
        internal bool OmitDeclaration(ISymbol symbol) => OmitDeclaration(Id(symbol));

        /// <summary>Source sites whose Roslyn operation could not be bound, including the original expression.</summary>
        public SortedSet<string> UnresolvedOperations { get; } = new(StringComparer.Ordinal);

        /// <summary>All indexed declarations outside the closure, ordered for reproducible reports.</summary>
        public IEnumerable<string> Removed => Symbols.Keys.Where(key => !Kept.ContainsKey(key)).Order(StringComparer.Ordinal);

        /// <summary>Indexes all supplied source models before traversing any root, allowing edges across modules.</summary>
        public static TypeScriptReachability Analyze(IEnumerable<SemanticModel> models, IReadOnlyDictionary<string,string> roots) {
            if (roots == null || roots.Count == 0) throw new ArgumentException("At least one identified entry point is required.", nameof(roots));
            var plan = new TypeScriptReachability();
            foreach (var model in models) {
                if (!plan.Models.TryAdd(model.SyntaxTree, model)) continue;
                foreach (var syntax in model.SyntaxTree.GetRoot().DescendantNodes().OfType<MemberDeclarationSyntax>()) {
                    if (syntax is BaseTypeDeclarationSyntax || syntax is DelegateDeclarationSyntax) {
                        if (model.GetDeclaredSymbol(syntax) is INamedTypeSymbol type) plan.Index(type);
                    }
                }
            }
            foreach (var root in roots.OrderBy(pair => pair.Key, StringComparer.Ordinal)) {
                plan.AddRoot(root.Key, root.Value);
            }
            plan.MarkModuleInitializers();
            while (plan.Pending.TryDequeue(out var id)) plan.Visit(id, plan.Symbols[id]);
            return plan;
        }

        /// <summary>Resolves an exact documentation id or an external type contract into declarations.</summary>
        void AddRoot(string key, string origin) {
            if (Symbols.ContainsKey(key)) {
                Mark(key, null, origin);
                return;
            }
            int separator = key.LastIndexOf('.');
            if (key != "*" && separator < 0) throw new ArgumentException("Unknown reachability root: " + key);
            string name = key == "*" ? null : key[..separator];
            string externalMember = key == "*" ? "*" : key[(separator + 1)..];
            var matches = Symbols.Values.OfType<INamedTypeSymbol>().Where(type => name == null || type.Name == name || type.ToDisplayString() == name).ToArray();
            if (matches.Length == 0) throw new ArgumentException("Unknown browser contract: " + key);
            foreach (var type in matches) {
                Mark(Id(type), null, origin);
                var members = type.GetMembers(externalMember);
                if (externalMember == "*" || members.Length == 0) {
                    // Synthetic factories, inherited names and renamed overloads can expose the instance.
                    Expose(type, Id(type));
                } else {
                    foreach (var member in members) {
                        string memberId = Id(member);
                        Mark(memberId, null, origin);
                        ExposeSignature(member, memberId);
                    }
                }
            }
        }

        /// <summary>Keeps the observable surface of values crossing the external language boundary.</summary>
        void Expose(ITypeSymbol signature, string parent) {
            if (signature is IArrayTypeSymbol array) Expose(array.ElementType, parent);
            if (signature is not INamedTypeSymbol type) return;
            foreach (var argument in type.TypeArguments) Expose(argument, parent);
            string key = Id(type);
            if (key == null || !Symbols.ContainsKey(key) || !Exposed.Add(key)) return;
            Mark(key, parent, "browser-visible type");
            Expose(type.BaseType, key);
            foreach (var member in type.GetMembers()) {
                if (member.IsImplicitlyDeclared || member is INamedTypeSymbol || member is IMethodSymbol { AssociatedSymbol: not null }) continue;
                string id = Id(member);
                if (id == null) continue;
                Mark(id, key, "external browser contract", true);
                ExposeSignature(member, id);
            }
        }

        /// <summary>Follows values returned to, supplied by, or implemented in the external consumer.</summary>
        void ExposeSignature(ISymbol member, string id) {
            if (member is IMethodSymbol method) {
                Expose(method.ReturnType, id);
                foreach (var parameter in method.Parameters) Expose(parameter.Type, id);
            } else if (member is IPropertySymbol property) Expose(property.Type, id);
            else if (member is IFieldSymbol field) Expose(field.Type, id);
            else if (member is IEventSymbol evt) Expose(evt.Type, id);
        }

        /// <summary>Returns the external entry, then each declaration on its witness path to the target.</summary>
        public IEnumerable<string> PathTo(string id) {
            var path = new Stack<string>();
            while (id != null) {
                path.Push(id);
                if (Kept[id] == null) path.Push(Reasons[id]);
                id = Kept[id];
            }
            return path;
        }

        /// <summary>Unknown or synthesized symbols have no removal proof and remain eligible for emission.</summary>
        public bool ShouldEmit(string id) => string.IsNullOrEmpty(id) || !Symbols.ContainsKey(id) || Kept.ContainsKey(id);

        /// <summary>Queries the original declaration even when Roslyn bound a constructed generic symbol.</summary>
        public bool ShouldEmit(ISymbol symbol) => ShouldEmit(Id(symbol));

        /// <summary>Normalizes constructed symbols, reduced extension methods and accessors to source declarations.</summary>
        static string Id(ISymbol symbol) {
            if (symbol is IMethodSymbol method) symbol = method.AssociatedSymbol ?? method.ReducedFrom ?? method;
            return symbol?.OriginalDefinition.GetDocumentationCommentId();
        }

        /// <summary>Collects declarations and dispatch relationships without making implementations roots.</summary>
        void Index(INamedTypeSymbol type) {
            string typeId = Id(type);
            if (Symbols.TryGetValue(typeId, out var existing) && !existing.ContainingAssembly.Identity.Equals(type.ContainingAssembly.Identity)) {
                throw new ArgumentException("Ambiguous declaration identity across input assemblies: " + typeId);
            }
            Symbols[typeId] = type;
            foreach (var member in type.GetMembers()) {
                if (member is INamedTypeSymbol || member is IMethodSymbol { AssociatedSymbol: not null } ||
                    member is IFieldSymbol { IsImplicitlyDeclared: true }) continue;
                var id = Id(member);
                if (id == null) continue;
                Symbols[id] = member;
                var slot = OverriddenMember(member);
                while (slot != null) {
                    AddDispatch(slot, member);
                    slot = OverriddenMember(slot);
                }
            }
            foreach (var contract in type.AllInterfaces) {
                foreach (var slot in contract.GetMembers()) {
                    var target = type.FindImplementationForInterfaceMember(slot);
                    if (target != null) AddDispatch(slot, target);
                }
            }
        }

        /// <summary>Gets the directly overridden accessor, event or method slot.</summary>
        static ISymbol OverriddenMember(ISymbol member) => member switch {
            IMethodSymbol m => m.OverriddenMethod,
            IPropertySymbol p => p.OverriddenProperty,
            IEventSymbol e => e.OverriddenEvent,
            _ => null
        };

        /// <summary>Indexes one runtime dispatch edge without relying on matching method spellings.</summary>
        void AddDispatch(ISymbol slot, ISymbol target) {
            var key = Id(slot);
            var value = Id(target);
            if (key == null || value == null || key == value) return;
            if (!Dispatch.TryGetValue(key, out var targets)) Dispatch[key] = targets = new();
            targets.Add(value);
        }

        /// <summary>Records the first witness and schedules each declaration once, including cycles.</summary>
        void Mark(string id, string parent, string reason, bool dynamic = false) {
            if (id == null || !Symbols.ContainsKey(id)) return;
            if (dynamic) {
                if (!Dynamic.TryGetValue(id, out var sites)) Dynamic[id] = sites = new(StringComparer.Ordinal);
                sites.Add(parent + " -> " + reason);
            }
            if (!Kept.TryAdd(id, parent)) return;
            Reasons.Add(id, reason);
            Pending.Enqueue(id);
        }

        /// <summary>Retains referenced element and argument types as well as the generic declaration.</summary>
        void Reference(ITypeSymbol type, string parent) {
            if (type is IArrayTypeSymbol array) Reference(array.ElementType, parent);
            if (type is not INamedTypeSymbol named) return;
            Mark(Id(named), parent, "type reference");
            foreach (var argument in named.TypeArguments) Reference(argument, parent);
        }

        /// <summary>Detects generated module evaluation effects independently of ordinary call reachability.</summary>
        void MarkModuleInitializers() {
            foreach (var pair in Symbols) {
                if (pair.Value.IsStatic && HasEffectfulInitializer(pair.Value) ||
                    pair.Value is IMethodSymbol { MethodKind: MethodKind.StaticConstructor, IsImplicitlyDeclared: false }) {
                    Mark(pair.Key, null, "module evaluation: static initialization");
                }
            }
        }

        /// <summary>Finds the model for additional parts of a partial source declaration.</summary>
        SemanticModel ModelFor(ISymbol symbol, SyntaxTree tree) {
            if (Models.TryGetValue(tree, out var model)) return model;
            var compilation = Models.Values.Select(m => m.Compilation).First(c => c.ContainsSyntaxTree(tree));
            return Models[tree] = compilation.GetSemanticModel(tree);
        }

        /// <summary>Only a compile-time constant is considered removable without observing its initializer.</summary>
        bool HasEffectfulInitializer(ISymbol member) {
            foreach (var syntax in member.DeclaringSyntaxReferences) {
                var value = syntax.GetSyntax() switch {
                    VariableDeclaratorSyntax field => field.Initializer?.Value,
                    PropertyDeclarationSyntax property => property.Initializer?.Value,
                    _ => null
                };
                if (value != null && !ModelFor(member, value.SyntaxTree).GetConstantValue(value).HasValue) return true;
            }
            return false;
        }

        /// <summary>Follows ownership, inheritance, implementation slots, signatures and executable references.</summary>
        void Visit(string id, ISymbol symbol) {
            Mark(Id(symbol.ContainingType), id, "declaring type");
            foreach (var attribute in symbol.GetAttributes()) {
                Reference(attribute.AttributeClass, id);
                foreach (var argument in attribute.ConstructorArguments) ReferenceAttributeValue(argument, id);
                foreach (var argument in attribute.NamedArguments) {
                    ReferenceAttributeValue(argument.Value, id);
                    foreach (var member in attribute.AttributeClass.GetMembers(argument.Key)) Mark(Id(member), id, "named attribute argument");
                }
                Mark(Id(attribute.AttributeConstructor), id, "attribute construction");
            }
            if (Dispatch.TryGetValue(id, out var targets)) {
                foreach (var target in targets) Mark(target, id, "virtual or interface dispatch", true);
            }
            if (symbol is INamedTypeSymbol type) {
                foreach (var observer in RuntimeObservers) observer(type);
                Reference(type.BaseType, id);
                foreach (var contract in type.Interfaces) Reference(contract, id);
                foreach (var contract in type.AllInterfaces.Where(contract => !Symbols.ContainsKey(Id(contract)))) {
                    foreach (var slot in contract.GetMembers()) Mark(Id(type.FindImplementationForInterfaceMember(slot)), id, "external interface dispatch", true);
                }
                foreach (var member in type.GetMembers()) {
                    if (OverriddenMember(member) is ISymbol slot && !Symbols.ContainsKey(Id(slot))) Mark(Id(member), id, "external virtual dispatch", true);
                    if (member is IMethodSymbol method && (method.MethodKind is MethodKind.Constructor or MethodKind.Destructor or MethodKind.UserDefinedOperator or MethodKind.Conversion ||
                        method.Name is "GetEnumerator" or "MoveNext" or "Deconstruct" or "Dispose" or "GetAwaiter") ||
                        member.Name == "Current" || HasEffectfulInitializer(member)) Mark(Id(member), id, "construction or implicit execution");
                }
                return;
            }
            if (symbol is IMethodSymbol signature) {
                Reference(signature.ReturnType, id);
                foreach (var parameter in signature.Parameters) Reference(parameter.Type, id);
            }
            foreach (var declaration in symbol.DeclaringSyntaxReferences) {
                var node = declaration.GetSyntax();
                var model = ModelFor(symbol, node.SyntaxTree);
                var operation = model.GetOperation(node);
                if (operation != null) FollowOperation(id, operation);
                foreach (var expression in node.DescendantNodesAndSelf().OfType<ExpressionSyntax>()) {
                    var binding = model.GetSymbolInfo(expression);
                    var target = binding.Symbol;
                    Mark(Id(target), id, "source reference");
                    foreach (var candidate in binding.CandidateSymbols) Mark(Id(candidate), id, "ambiguous binding", true);
                    var info = model.GetTypeInfo(expression);
                    Reference(info.Type, id);
                    Reference(info.ConvertedType, id);
                    if (expression is InvocationExpressionSyntax call && target is IMethodSymbol called) ObserveCall(id, model, call, called);
                    if (info.Type?.TypeKind == TypeKind.Dynamic) Observe(id, null, null, "dynamic receiver", null);
                }
                if (symbol is IFieldSymbol field) Reference(field.Type, id);
                if (symbol is IPropertySymbol property) Reference(property.Type, id);
                if (symbol is IEventSymbol evt) Reference(evt.Type, id);
            }
        }

        /// <summary>Retains type tokens passed to attributes, including arrays of known serializer subtypes.</summary>
        void ReferenceAttributeValue(TypedConstant value, string parent) {
            if (value.Kind == TypedConstantKind.Array) {
                if (!value.IsNull) foreach (var element in value.Values) ReferenceAttributeValue(element, parent);
            } else if (value.Value is ITypeSymbol type) Reference(type, parent);
        }

        /// <summary>Includes implicit compiler-selected calls, operators, conversions and delegate targets.</summary>
        void FollowOperation(string parent, IOperation operation) {
            ISymbol target = operation switch {
                IInvocationOperation call => call.TargetMethod,
                IObjectCreationOperation creation => creation.Constructor,
                IMemberReferenceOperation reference => reference.Member,
                IConversionOperation conversion => conversion.OperatorMethod,
                IBinaryOperation binary => binary.OperatorMethod,
                IUnaryOperation unary => unary.OperatorMethod,
                IIncrementOrDecrementOperation increment => increment.OperatorMethod,
                ICompoundAssignmentOperation assignment => assignment.OperatorMethod,
                _ => null
            };
            Mark(Id(target), parent, operation.IsImplicit ? "implicit compiler-selected operation" : "bound operation");
            if (operation is IInvalidOperation && !IsAnimationFrameBinding(operation.Syntax)) {
                UnresolvedOperations.Add(parent + " [" + operation.Syntax.Kind() + "] " + operation.Syntax.ToString().Split('\n')[0]);
                ObserveUnbound(parent, operation.Syntax);
            }
            foreach (var child in operation.ChildOperations) FollowOperation(parent, child);
        }

        /// <summary>Bounds unbound host calls by their emitted property key. Objects passed across the host boundary escape.</summary>
        void ObserveUnbound(string parent, SyntaxNode syntax) {
            var model = Models[syntax.SyntaxTree];
            ExpressionSyntax access = syntax as ExpressionSyntax;
            ArgumentListSyntax arguments = null;
            if (syntax is InvocationExpressionSyntax call) {
                access = call.Expression;
                arguments = call.ArgumentList;
            } else if (syntax is ObjectCreationExpressionSyntax creation) {
                access = creation.Type;
                arguments = creation.ArgumentList;
            }
            if (arguments != null) {
                foreach (var argument in arguments.Arguments) {
                    var info = model.GetTypeInfo(argument.Expression);
                    Expose(info.Type ?? info.ConvertedType, parent);
                    foreach (var candidate in model.GetMemberGroup(argument.Expression)) Mark(Id(candidate), parent, "callback passed to host", true);
                }
            }
            string name = access switch {
                MemberAccessExpressionSyntax member => member.Name.Identifier.ValueText,
                SimpleNameSyntax simple => simple.Identifier.ValueText,
                _ => null
            };
            if (name != null) {
                foreach (var type in Symbols.Values.OfType<INamedTypeSymbol>().Where(t => t.Name == name))
                    Mark(Id(type), parent, "unresolved type or member name: " + name, true);
            }
            Observe(parent, null, name, name == null ? "unresolved source operation" : "unresolved host or member: " + name, null);
        }

        /// <summary>The browser frame scheduler receives a callback. Roslyn leaves its global name unbound in browser-only C#.</summary>
        static bool IsAnimationFrameBinding(SyntaxNode syntax) {
            var call = syntax as InvocationExpressionSyntax ?? syntax.Parent as InvocationExpressionSyntax;
            return call?.Expression is IdentifierNameSyntax { Identifier.ValueText: "requestAnimationFrame" } &&
                (syntax == call || syntax == call.Expression) &&
                call.ArgumentList.Arguments.Count == 1 &&
                call.ArgumentList.Arguments[0].Expression is AnonymousFunctionExpressionSyntax;
        }

        /// <summary>Constrains late-bound calls by known target type or member name whenever available.</summary>
        void ObserveCall(string id, SemanticModel model, InvocationExpressionSyntax call, IMethodSymbol method) {
            string owner = method.ContainingType.ToDisplayString();
            bool serialize = owner is "System.Text.Json.JsonSerializer" or "Newtonsoft.Json.JsonConvert";
            bool activate = (owner is "System.Activator" or "System.Reflection.Assembly" or "System.AppDomain") &&
                method.Name.StartsWith("CreateInstance", StringComparison.Ordinal);
            if (owner == "System.Delegate" && method.Name == "CreateDelegate" && method.Parameters.Any(p => p.Type.SpecialType == SpecialType.System_String)) {
                // Named overloads allow case-insensitive binding and dynamic receiver types.
                Observe(id, null, null, owner + "." + method.Name, s => s is IMethodSymbol);
                return;
            }
            if (!serialize && !activate && owner != "System.Type" && !owner.StartsWith("System.Reflection.", StringComparison.Ordinal)) return;
            var known = call.ArgumentList.Arguments.Select(a => a.Expression).OfType<TypeOfExpressionSyntax>().FirstOrDefault();
            if (call.Expression is MemberAccessExpressionSyntax { Expression: TypeOfExpressionSyntax receiver }) known = receiver;
            ITypeSymbol target = known == null ? method.TypeArguments.FirstOrDefault() : model.GetTypeInfo(known.Type).Type;
            var name = call.ArgumentList.Arguments.FirstOrDefault()?.Expression;
            string literal = name == null ? null : model.GetConstantValue(name).Value as string;
            if (owner == "System.Type" && method.Name == "IsAssignableFrom") return;
            if (method.Name == "GetType" && literal != null) {
                string requested = literal.Split(',')[0].Trim().TrimEnd('[', ']');
                var matches = Symbols.Values.OfType<INamedTypeSymbol>().Where(t => t.ToDisplayString() == requested).ToArray();
                if (matches.Length != 0) {
                    foreach (var type in matches) Mark(Id(type), id, "type activated by name: " + literal, true);
                    return;
                }
            }
            if (method.Name is "GetType" or "GetTypes" or "GetExportedTypes" || activate && method.Parameters.Any(p => p.Type.SpecialType == SpecialType.System_String)) {
                foreach (var type in Symbols.Values.OfType<INamedTypeSymbol>()) Mark(Id(type), id, "unbounded runtime type lookup", true);
            }
            if (method.Name is "GetType" or "GetTypes" or "GetExportedTypes" or "GetGenericArguments" or "GetElementType") {
                return;
            }
            Func<ISymbol,bool> filter = activate ? s => s is IMethodSymbol {MethodKind: MethodKind.Constructor} : null;
            if (owner == "System.Reflection.PropertyInfo" || method.Name is "GetProperties" or "GetProperty") filter = s => s is IPropertySymbol;
            else if (owner == "System.Reflection.FieldInfo" || method.Name is "GetFields" or "GetField") filter = s => s is IFieldSymbol;
            else if (owner == "System.Reflection.MethodInfo" || method.Name is "GetMethods" or "GetMethod") filter = s => s is IMethodSymbol;
            else if (owner == "System.Reflection.ConstructorInfo" || method.Name is "GetConstructors" or "GetConstructor") filter = s => s is IMethodSymbol {MethodKind: MethodKind.Constructor};
            if (serialize) filter = s => (s is IFieldSymbol or IPropertySymbol) &&
                (!s.IsStatic || owner == "Newtonsoft.Json.JsonConvert" && s.GetAttributes().Length != 0) || s is IMethodSymbol m &&
                (m.MethodKind == MethodKind.Constructor || m.GetAttributes().Length != 0 || m.Name.Contains("Serializ", StringComparison.Ordinal));
            // Serializers traverse inherited and nested contracts and runtime subtypes.
            Observe(id, serialize ? null : target, method.Name is "GetField" or "GetProperty" or "GetMethod" ? literal : null,
                owner + "." + method.Name, filter);
        }

        /// <summary>Retains the observable family, widening to every candidate if the runtime type is unknown.</summary>
        void Observe(string parent, ITypeSymbol target, string name, string reason, Func<ISymbol,bool> filter) {
            if (!Observations.Add((target?.ToDisplayString() ?? "*") + "/" + name + "/" + reason)) return;
            Action<INamedTypeSymbol> retain = type => {
                if (target is INamedTypeSymbol { IsSealed: true } exact) {
                    var candidate = exact;
                    while (candidate != null && Id(candidate) != Id(type)) candidate = candidate.BaseType;
                    if (candidate == null) return;
                }
                foreach (var member in type.GetMembers()) {
                    if ((name == null || string.Equals(member.Name, name, StringComparison.OrdinalIgnoreCase)) && (filter == null || filter(member))) Mark(Id(member), parent, reason, true);
                }
            };
            RuntimeObservers.Add(retain);
            foreach (var type in Symbols.Values.OfType<INamedTypeSymbol>().Where(t => Kept.ContainsKey(Id(t))).ToArray()) retain(type);
        }
    }
}
