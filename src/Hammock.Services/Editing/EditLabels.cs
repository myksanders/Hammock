namespace Hammock.Services.Editing;

/// <summary>
/// The labels of the edits <see cref="ProjectCommands"/> and <see cref="TemplateCommands"/> make, as keys. The app shows them translated
/// ("Undo Rename field") from <c>Strings.resx</c> entries named <c>Edit_&lt;key&gt;</c>; a test checks that every
/// key has one. Layers below the app never hold user-visible text.
/// </summary>
public static class EditLabels
{
    public const string RenameProject = nameof(RenameProject);
    public const string AddField = nameof(AddField);
    public const string RenameField = nameof(RenameField);
    public const string ChangeFieldType = nameof(ChangeFieldType);
    public const string DeleteField = nameof(DeleteField);
    public const string MoveField = nameof(MoveField);
    public const string AddChoice = nameof(AddChoice);
    public const string RenameChoice = nameof(RenameChoice);
    public const string RemoveChoice = nameof(RemoveChoice);
    public const string MergeChoices = nameof(MergeChoices);
    public const string MoveChoice = nameof(MoveChoice);
    public const string AddSet = nameof(AddSet);
    public const string RenameSet = nameof(RenameSet);
    public const string ChangeCardSize = nameof(ChangeCardSize);
    public const string DeleteSet = nameof(DeleteSet);
    public const string MoveSet = nameof(MoveSet);
    public const string MoveCards = nameof(MoveCards);
    public const string AddCard = nameof(AddCard);
    public const string DuplicateCards = nameof(DuplicateCards);
    public const string DeleteCards = nameof(DeleteCards);
    public const string ReplaceText = nameof(ReplaceText);
    public const string EditValue = nameof(EditValue);
    public const string EditValues = nameof(EditValues);
    public const string ImportCsv = nameof(ImportCsv);

    public const string NewTemplate = nameof(NewTemplate);
    public const string RenameTemplate = nameof(RenameTemplate);
    public const string DeleteTemplate = nameof(DeleteTemplate);
    public const string UseTemplate = nameof(UseTemplate);
    public const string AddLayer = nameof(AddLayer);
    public const string DeleteLayers = nameof(DeleteLayers);
    public const string RenameLayer = nameof(RenameLayer);
    public const string ShowLayer = nameof(ShowLayer);
    public const string HideLayer = nameof(HideLayer);
    public const string LockLayer = nameof(LockLayer);
    public const string UnlockLayer = nameof(UnlockLayer);
    public const string EditLayer = nameof(EditLayer);
    public const string MoveLayers = nameof(MoveLayers);
    public const string ResizeLayer = nameof(ResizeLayer);
    public const string RotateLayers = nameof(RotateLayers);
    public const string AlignLayers = nameof(AlignLayers);
    public const string DistributeLayers = nameof(DistributeLayers);
    public const string ArrangeLayers = nameof(ArrangeLayers);
    public const string Group = nameof(Group);
    public const string Ungroup = nameof(Ungroup);
    public const string DrawPath = nameof(DrawPath);
    public const string EditPath = nameof(EditPath);
    public const string AddAnchor = nameof(AddAnchor);
    public const string DeleteAnchor = nameof(DeleteAnchor);
    public const string DeleteLine = nameof(DeleteLine);
    public const string CutPath = nameof(CutPath);
    public const string SetFill = nameof(SetFill);
    public const string SetStroke = nameof(SetStroke);
    public const string SetBlend = nameof(SetBlend);
    public const string SetScaling = nameof(SetScaling);
    public const string CornerRadius = nameof(CornerRadius);
    public const string EditText = nameof(EditText);
    public const string Font = nameof(Font);
    public const string FontSize = nameof(FontSize);
    public const string TextColour = nameof(TextColour);
    public const string AlignText = nameof(AlignText);
    public const string Leading = nameof(Leading);
    public const string ShrinkToFit = nameof(ShrinkToFit);
    public const string AlignTextDown = nameof(AlignTextDown);
    public const string ParagraphSpacing = nameof(ParagraphSpacing);
    public const string ParagraphDivider = nameof(ParagraphDivider);
    public const string ParagraphBullet = nameof(ParagraphBullet);
    public const string JoinPaths = nameof(JoinPaths);
    public const string AddGuide = nameof(AddGuide);
    public const string Respace = nameof(Respace);
    public const string Reorder = nameof(Reorder);
    public const string EditGradient = nameof(EditGradient);
    public const string ConvertToPath = nameof(ConvertToPath);
    public const string CreateOutlines = nameof(CreateOutlines);
    public const string ReplaceSymbolArt = nameof(ReplaceSymbolArt);
    public const string MoveGuide = nameof(MoveGuide);
    public const string RemoveGuide = nameof(RemoveGuide);
    public const string ParagraphStyle = nameof(ParagraphStyle);
    public const string AddParagraph = nameof(AddParagraph);
    public const string RemoveParagraph = nameof(RemoveParagraph);
    public const string MoveParagraph = nameof(MoveParagraph);
    public const string PlaceGraphic = nameof(PlaceGraphic);
    public const string MakeClippingMask = nameof(MakeClippingMask);
    public const string ReleaseClippingMask = nameof(ReleaseClippingMask);
    public const string BindProperty = nameof(BindProperty);
    public const string UnbindProperty = nameof(UnbindProperty);
    public const string ShowWhen = nameof(ShowWhen);
    public const string MoveInPanel = nameof(MoveInPanel);
    public const string Duplicate = nameof(Duplicate);
    public const string NewFolder = nameof(NewFolder);
    public const string ShowAlways = nameof(ShowAlways);
    public const string AddRule = nameof(AddRule);
    public const string EditRule = nameof(EditRule);
    public const string DeleteRule = nameof(DeleteRule);
    public const string MoveRule = nameof(MoveRule);
    public const string AddSwatch = nameof(AddSwatch);
    public const string RenameSwatch = nameof(RenameSwatch);
    public const string RecolourSwatch = nameof(RecolourSwatch);
    public const string DeleteSwatch = nameof(DeleteSwatch);
    public const string MoveSwatch = nameof(MoveSwatch);
    public const string AddParagraphStyle = nameof(AddParagraphStyle);
    public const string RenameParagraphStyle = nameof(RenameParagraphStyle);
    public const string RedefineParagraphStyle = nameof(RedefineParagraphStyle);
    public const string DeleteParagraphStyle = nameof(DeleteParagraphStyle);
    public const string AddSymbol = nameof(AddSymbol);
    public const string RenameSymbol = nameof(RenameSymbol);
    public const string SymbolPlacement = nameof(SymbolPlacement);
    public const string SymbolSize = nameof(SymbolSize);
    public const string SymbolTint = nameof(SymbolTint);
    public const string DeleteSymbol = nameof(DeleteSymbol);
    public const string MoveSymbol = nameof(MoveSymbol);
    public const string AddKeyword = nameof(AddKeyword);
    public const string RenameKeyword = nameof(RenameKeyword);
    public const string KeywordSpellings = nameof(KeywordSpellings);
    public const string KeywordStyle = nameof(KeywordStyle);
    public const string KeywordReminder = nameof(KeywordReminder);
    public const string KeywordShowReminder = nameof(KeywordShowReminder);
    public const string DeleteKeyword = nameof(DeleteKeyword);
    public const string MoveKeyword = nameof(MoveKeyword);
    public const string ReminderStyle = nameof(ReminderStyle);
    public const string TemplateReminders = nameof(TemplateReminders);
    public const string ParagraphRulesText = nameof(ParagraphRulesText);
    public const string AddTextRule = nameof(AddTextRule);
    public const string RenameTextRule = nameof(RenameTextRule);
    public const string TextRulePattern = nameof(TextRulePattern);
    public const string TextRuleIgnoreCase = nameof(TextRuleIgnoreCase);
    public const string TextRuleEnabled = nameof(TextRuleEnabled);
    public const string TextRuleStyle = nameof(TextRuleStyle);
    public const string TextRuleTemplates = nameof(TextRuleTemplates);
    public const string DeleteTextRule = nameof(DeleteTextRule);
    public const string MoveTextRule = nameof(MoveTextRule);
    public const string CopyPrintSetup = nameof(CopyPrintSetup);
    public const string NewBack = nameof(NewBack);
    public const string UseBack = nameof(UseBack);
    public const string ChangePrintSetup = nameof(ChangePrintSetup);
    public const string RenamePrintSetup = nameof(RenamePrintSetup);
    public const string DeletePrintSetup = nameof(DeletePrintSetup);
    public const string MovePrintSetup = nameof(MovePrintSetup);

    public const string ArtFolder = nameof(ArtFolder);
    public const string ArtPattern = nameof(ArtPattern);
    public const string LinkArt = nameof(LinkArt);
    public const string UnlinkArt = nameof(UnlinkArt);
    public const string PlaceArt = nameof(PlaceArt);
    public const string ResetArtPlacement = nameof(ResetArtPlacement);

    public const string AddLook = nameof(AddLook);
    public const string ProjectLight = nameof(ProjectLight);
    public const string RemoveLook = nameof(RemoveLook);
    public const string AddNode = nameof(AddNode);

    public const string AddRecipe = nameof(AddRecipe);
    public const string DeleteNodes = nameof(DeleteNodes);
    public const string DuplicateNodes = nameof(DuplicateNodes);
    public const string MoveNodes = nameof(MoveNodes);
    public const string ChangeNodeSetting = nameof(ChangeNodeSetting);
    public const string ConnectNodes = nameof(ConnectNodes);
    public const string DisconnectNodes = nameof(DisconnectNodes);
    public const string GroupNodes = nameof(GroupNodes);
    public const string UngroupNodes = nameof(UngroupNodes);
    public const string RenameNode = nameof(RenameNode);
    public const string MuteNodes = nameof(MuteNodes);
    public const string UnmuteNodes = nameof(UnmuteNodes);

    public const string RestoreSnapshot = nameof(RestoreSnapshot);

    /// <summary>Every label key, for the test that checks they are all translated.</summary>
    public static IReadOnlyList<string> All { get; } =
        [.. typeof(EditLabels).GetFields().Where(f => f.IsLiteral).Select(f => (string)f.GetRawConstantValue()!)];
}
