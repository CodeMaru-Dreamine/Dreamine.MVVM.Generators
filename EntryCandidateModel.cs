using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Dreamine.MVVM.Generators
{
    /// <summary>
    /// \if KO
    /// <para>Entry Candidate Model 기능과 관련 상태를 캡슐화합니다.</para>
    /// \endif
    /// \if EN
    /// <para>Encapsulates entry candidate model functionality and related state.</para>
    /// \endif
    /// </summary>
    internal sealed class EntryCandidateModel
    {
        /// <summary>
        /// \if KO
        /// <para>대상 클래스 심볼을 가져옵니다.</para>
        /// \endif
        /// \if EN
        /// <para>Gets the class symbol value.</para>
        /// \endif
        /// </summary>
        public INamedTypeSymbol ClassSymbol { get; }

        /// <summary>
        /// \if KO
        /// <para>대상 클래스 선언 구문을 가져옵니다.</para>
        /// \endif
        /// \if EN
        /// <para>Gets the class declaration value.</para>
        /// \endif
        /// </summary>
        public ClassDeclarationSyntax ClassDeclaration { get; }

        /// <summary>
        /// \if KO
        /// <para>대상 네임스페이스를 가져옵니다.</para>
        /// \endif
        /// \if EN
        /// <para>Gets the namespace value.</para>
        /// \endif
        /// </summary>
        public string Namespace { get; }

        /// <summary>
        /// \if KO
        /// <para>대상 클래스 이름을 가져옵니다.</para>
        /// \endif
        /// \if EN
        /// <para>Gets the class name value.</para>
        /// \endif
        /// </summary>
        public string ClassName { get; }

        /// <summary>
        /// \if KO
        /// <para>partial 선언 여부를 가져옵니다.</para>
        /// \endif
        /// \if EN
        /// <para>Gets the is partial value.</para>
        /// \endif
        /// </summary>
        public bool IsPartial { get; }

        /// <summary>
        /// \if KO
        /// <para>Application 상속 여부를 가져옵니다.</para>
        /// \endif
        /// \if EN
        /// <para>Gets the is application derived value.</para>
        /// \endif
        /// </summary>
        public bool IsApplicationDerived { get; }

        /// <summary>
        /// \if KO
        /// <para><see cref="EntryCandidateModel"/> 클래스의 새 인스턴스를 초기화합니다.</para>
        /// \endif
        /// \if EN
        /// <para>Initializes a new instance of the <see cref="EntryCandidateModel"/> class with the specified settings.</para>
        /// \endif
        /// </summary>
        /// <param name="classSymbol">
        /// \if KO
        /// <para>대상 클래스 심볼입니다.</para>
        /// \endif
        /// \if EN
        /// <para>The <see cref="INamedTypeSymbol"/> value used for class symbol.</para>
        /// \endif
        /// </param>
        /// <param name="classDeclaration">
        /// \if KO
        /// <para>대상 클래스 선언 구문입니다.</para>
        /// \endif
        /// \if EN
        /// <para>The <see cref="ClassDeclarationSyntax"/> value used for class declaration.</para>
        /// \endif
        /// </param>
        /// <param name="namespace">
        /// \if KO
        /// <para>대상 네임스페이스입니다.</para>
        /// \endif
        /// \if EN
        /// <para>The <see cref="string"/> value used for namespace.</para>
        /// \endif
        /// </param>
        /// <param name="className">
        /// \if KO
        /// <para>대상 클래스 이름입니다.</para>
        /// \endif
        /// \if EN
        /// <para>The <see cref="string"/> value used for class name.</para>
        /// \endif
        /// </param>
        /// <param name="isPartial">
        /// \if KO
        /// <para>partial 선언 여부입니다.</para>
        /// \endif
        /// \if EN
        /// <para>The <see cref="bool"/> value used for is partial.</para>
        /// \endif
        /// </param>
        /// <param name="isApplicationDerived">
        /// \if KO
        /// <para>Application 상속 여부입니다.</para>
        /// \endif
        /// \if EN
        /// <para>The <see cref="bool"/> value used for is application derived.</para>
        /// \endif
        /// </param>
        public EntryCandidateModel(
            INamedTypeSymbol classSymbol,
            ClassDeclarationSyntax classDeclaration,
            string @namespace,
            string className,
            bool isPartial,
            bool isApplicationDerived)
        {
            ClassSymbol = classSymbol;
            ClassDeclaration = classDeclaration;
            Namespace = @namespace;
            ClassName = className;
            IsPartial = isPartial;
            IsApplicationDerived = isApplicationDerived;
        }
    }
}