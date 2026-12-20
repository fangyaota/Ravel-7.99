namespace Ravel;

public enum TokenType
{

    Number,
    String,
    Char,

    Identifier,

    AttributeOpen,

    LeftParen,
    RightParen,
    LeftBracket,
    RightBracket,
    LeftBrace,
    RightBrace,

    Colon,
    At,
    DictArrow,

    ColonEqual,
    ColonColon,
    ColonColonEqual,
    Arrow,
    Equal,
    PipeLeft,
    PipeInto,
    BindArrow,

    EqualEqual,
    EqualEqualEqual,
    NotEqual,
    NotEqualEqual,
    Less,
    Greater,
    LessEqual,
    GreaterEqual,
    Subtype,
    Supertype,

    AndAnd,
    OrOr,
    Pipe,
    And,
    Caret,
    Bang,

    Plus,
    Minus,
    PlusPlus,
    MinusMinus,
    Star,
    Slash,
    Percent,
    StarStar,

    ShiftLeft,
    ShiftRight,
    RotateLeft,
    RotateRight,

    PlusEqual,
    MinusEqual,
    StarEqual,
    StarStarEqual,
    SlashEqual,
    PercentEqual,

    Comma,
    Dot,
    DotDot,
    QuestionDot,

    Tilde,
    Coalesce,
    CoalesceEqual,

    Newline,
    EndOfFile,
}
