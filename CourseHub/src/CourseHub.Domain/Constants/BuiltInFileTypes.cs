namespace CourseHub.Domain.Constants;

public static class BuiltInFileTypes
{
    public static readonly IReadOnlyList<(string Code, string Label, int SortOrder)> All =
    [
        ("LectureNotes", "ملاحظات محاضرات", 10),
        ("Summary", "ملخص", 20),
        ("PreviousExam", "امتحان سابق", 30),
        ("UserCreatedExam", "امتحان من إعداد الطالب", 40),
        ("QuestionBank", "بنك أسئلة", 50),
        ("SolvedQuestions", "أسئلة محلولة", 60),
        ("Quiz", "كويز", 70),
        ("Assignment", "أسايمنت", 80),
        ("AssignmentSolution", "حل أسايمنت", 90),
        ("LabSheet", "شيت عملي", 100),
        ("Material", "ماتيريال", 110),
    ];
}
