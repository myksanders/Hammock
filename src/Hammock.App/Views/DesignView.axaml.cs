using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Hammock.App.Controls;
using Hammock.App.ViewModels;
using Hammock.Services.Design;

namespace Hammock.App.Views;

/// <summary>
/// The Design mode's panels. The keys follow Illustrator (decision J): V, M, L, F and T choose tools, arrows nudge
/// by a point (ten with Shift), Ctrl+G groups, Ctrl+] and Ctrl+[ arrange, Ctrl+7 makes a clipping mask,
/// Ctrl+0 fits the card. P and A are the pen and direct selection, and +, −, Shift+C and C the tools under the pen; Enter or Esc ends a pen path. Ctrl+J joins paths
/// as Illustrator's (the lead, 2026-12-22), Ctrl+D duplicates and F2 renames the selected layer in the layers panel.
/// </summary>
internal sealed partial class DesignView : UserControl
{
    private const double Nudge = 1;
    private const double BigNudge = 10;

    /// <summary>The node panel's height when shown; the splitter above it changes it, and it is kept while hidden.</summary>
    private double _nodePanelHeight = 300;

    /// <summary>
    /// The node panel's row takes the panel's height while it shows and nothing when hidden. The splitter resizes the
    /// row, so the panel must fill it rather than hold a height of its own (else a gap opens above and below it).
    /// </summary>
    private void SizeNodePanel()
    {
        var row = CanvasColumn.RowDefinitions[2];
        if (NodePanel.IsVisible)
        {
            row.MinHeight = 140;
            row.Height = new GridLength(_nodePanelHeight, GridUnitType.Pixel);
        }
        else
        {
            if (row.Height.IsAbsolute && row.ActualHeight > 0)
            {
                _nodePanelHeight = row.ActualHeight;
            }

            row.MinHeight = 0;
            row.Height = GridLength.Auto;
        }
    }

    public DesignView()
    {
        InitializeComponent();
        AddHandler(KeyDownEvent, OnKeyDown, RoutingStrategies.Tunnel);
        foreach (var box in new TextBox[] { NameBox, XBox, YBox, WidthBox, HeightBox, RotationBox, OpacityBox })
        {
            box.LostFocus += (_, _) => Model?.CommitProperties();
            box.KeyDown += OnPropertyKey;
            if (box is NumberBox number)
            {
                number.Stepped += (_, _) => Model?.CommitProperties();
            }
        }

        foreach (var box in new[] { PointXBox, PointYBox })
        {
            box.LostFocus += (_, _) => Model?.CommitPoints();
            box.Stepped += (_, _) => Model?.CommitPoints();
            box.KeyDown += (_, e) =>
            {
                if (e.Key == Key.Enter)
                {
                    Model?.CommitPoints();
                    e.Handled = true;
                }
            };
        }

        foreach (var box in new[] { AxisXBox, AxisYBox })
        {
            box.LostFocus += (_, _) => Model?.CommitAxes();
            box.Stepped += (_, _) => Model?.CommitAxes();
            box.KeyDown += (_, e) =>
            {
                if (e.Key == Key.Enter)
                {
                    Model?.CommitAxes();
                    e.Handled = true;
                }
            };
        }

        SpacingBox.LostFocus += (_, _) => Model?.CommitSpacing();
        SpacingBox.Stepped += (_, _) => Model?.CommitSpacing();
        SpacingBox.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                Model?.CommitSpacing();
                e.Handled = true;
            }
        };

        // A drag on a number box is one undo step, however many values it passed through.
        AddHandler(NumberBox.ScrubStartedEvent, (_, e) => MergeWhileDragged(e.Source));

        NodePanel.PropertyChanged += (_, e) =>
        {
            if (e.Property == IsVisibleProperty)
            {
                SizeNodePanel();
            }
        };
        SizeNodePanel();

        Canvas.PointerPressed += (_, _) => Canvas.Focus();
        Canvas.DoubleClicked += (_, point) =>
        {
            if (Model?.DoubleClickAt(point) == true)
            {
                PlaceTextEditor();
                Avalonia.Threading.Dispatcher.UIThread.Post(TextEditBox.FocusWords, Avalonia.Threading.DispatcherPriority.Input);
            }
        };
        Canvas.ViewChanged += (_, _) => PlaceTextEditor();
        WireLayerList();
        WireCardData();

        // The fill and outline boxes apply when left or on Enter, as the properties do.
        Commit(FillColourBox, a => a.CommitFillColour());
        Commit(AngleBox, a => a.CommitAngle());
        Commit(OutlineColourBox, a => a.CommitOutline());
        Commit(OutlineWidthBox, a => a.CommitOutline());
        Commit(DashesBox, a => a.CommitOutline());
        Commit(CornerBox, a => a.CommitCornerRadius());

        FinishHeightBox.LostFocus += (_, _) => Model?.Finish.CommitHeight();
        FinishHeightBox.Stepped += (_, _) => Model?.Finish.CommitHeight();
        FinishHeightBox.KeyDown += (_, e) =>
        {
            if (e.Key == Avalonia.Input.Key.Enter)
            {
                Model?.Finish.CommitHeight();
                e.Handled = true;
            }
        };

        // The text boxes too; the words box takes Enter as a new line, so its words apply when it's left (or on Ctrl+Enter).
        CommitText(SizeBox, t => t.CommitSize());
        CommitText(TextColourBox, t => t.CommitColour());
        CommitText(LeadingBox, t => t.CommitLeading());
        CommitText(SpaceBeforeBox, t => t.CommitSpaceBefore());
        CommitText(SpaceAfterBox, t => t.CommitSpaceAfter());
        CommitText(SpaceBetweenBox, t => t.CommitSpaceBetween());
        CommitText(BulletBox, t => t.CommitBullet());
        CommitText(BulletIndentBox, t => t.CommitBulletIndent());
        CommitText(DividerThicknessBox, t => t.CommitDivider());
        CommitText(DividerInsetBox, t => t.CommitDivider());
        CommitText(DividerColourBox, t => t.CommitDivider());
        CommitText(ShrinkToBox, t => t.CommitShrinkTo());
        SymbolSizeBox.LostFocus += (_, _) => Model?.Symbols.CommitSize();
        SymbolSizeBox.Stepped += (_, _) => Model?.Symbols.CommitSize();
        SymbolSizeBox.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter && Model is { } m)
            {
                m.Symbols.CommitSize();
                e.Handled = true;
            }
        };
        CommitKeyword(KeywordSpellingsBox, k => k.CommitSpellings());
        CommitKeyword(KeywordColourBox, k => k.CommitColour());
        CommitKeyword(ReminderColourBox, k => k.CommitReminderColour());
        CommitKeyword(KeywordReminderBox, k => k.CommitReminder());
        CommitTextRule(TextRulePatternBox, r => r.CommitPattern());
        CommitTextRule(TextRuleColourBox, r => r.CommitColour());
        ArtScaleBox.LostFocus += (_, _) => Model?.Art.CommitScale();
        ArtScaleBox.Stepped += (_, _) => Model?.Art.CommitScale();
        ArtScaleBox.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter && Model is { } m)
            {
                m.Art.CommitScale();
                e.Handled = true;
            }
        };
        WordsBox.LostFocus += (_, _) => Model?.Text.CommitWords();
        WordsBox.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key == Key.Enter && e.KeyModifiers.HasFlag(KeyModifiers.Control) && Model is { } m)
            {
                m.Text.CommitWords();
                e.Handled = true;
            }
        }, RoutingStrategies.Tunnel);
        StopList.AddHandler(LostFocusEvent, (_, e) => StopOf(e)?.Commit());
        StopList.AddHandler(NumberBox.SteppedEvent, (_, e) => StopOf(e)?.Commit());
        StopList.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key == Key.Enter && StopOf(e) is { } row)
            {
                row.Commit();
                e.Handled = true;
            }
        });
    }

    private DesignViewModel? Model => DataContext as DesignViewModel;

    private void PlaceTextEditor()
    {
        if (Model?.TextEditor is { } editor)
        {
            TextEditBox.PlaceUnder(Canvas, editor.Frame);
        }
    }

    private bool _showingSelection;

    /// <summary>Fits the card in the canvas whenever a different template opens.</summary>
    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (Model is { } model)
        {
            model.LayerSelectionChanged += (_, _) => ShowSelection(model);
            model.PropertyChanged += (_, args) =>
            {
                if (args.PropertyName == nameof(DesignViewModel.TextEditor))
                {
                    PlaceTextEditor();
                }

                if (args.PropertyName == nameof(DesignViewModel.Session))
                {
                    Avalonia.Threading.Dispatcher.UIThread.Post(Canvas.FitCard, Avalonia.Threading.DispatcherPriority.Background);
                }
            };
        }
    }

    private void Commit(TextBox box, Action<AppearanceViewModel> commit)
    {
        if (box is NumberBox number)
        {
            number.Stepped += (_, _) =>
            {
                if (Model is { } m)
                {
                    commit(m.Appearance);
                }
            };
        }

        box.LostFocus += (_, _) =>
        {
            if (Model is { } m)
            {
                commit(m.Appearance);
            }
        };
        box.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter && Model is { } m)
            {
                commit(m.Appearance);
                e.Handled = true;
            }
        };
    }

    // The Keywords panel's boxes apply when left or on Enter.
    private void CommitKeyword(TextBox box, Action<KeywordsViewModel> commit)
    {
        box.LostFocus += (_, _) =>
        {
            if (Model is { } m)
            {
                commit(m.Keywords);
            }
        };
        box.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter && Model is { } m)
            {
                commit(m.Keywords);
                e.Handled = true;
            }
        };
    }

    // The Text rules panel's boxes apply when left or on Enter.
    private void CommitTextRule(TextBox box, Action<TextRulesViewModel> commit)
    {
        box.LostFocus += (_, _) =>
        {
            if (Model is { } m)
            {
                commit(m.TextRules);
            }
        };
        box.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter && Model is { } m)
            {
                commit(m.TextRules);
                e.Handled = true;
            }
        };
    }

    private void CommitText(TextBox box, Action<TextViewModel> commit)
    {
        if (box is NumberBox number)
        {
            number.Stepped += (_, _) =>
            {
                if (Model is { } m)
                {
                    commit(m.Text);
                }
            };
        }

        box.LostFocus += (_, _) =>
        {
            if (Model is { } m)
            {
                commit(m.Text);
            }
        };
        box.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter && Model is { } m)
            {
                commit(m.Text);
                e.Handled = true;
            }
        };
    }

    private static StopRow? StopOf(RoutedEventArgs e) => (e.Source as Control)?.DataContext as StopRow;

    private void OnZoomFit(object? sender, RoutedEventArgs e) => Canvas.FitCard();

    private void OnLayerSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (!_showingSelection)
        {
            Model?.SelectLayers(LayerList.SelectedItems?.OfType<LayerRow>().Select(r => r.Id) ?? []);
        }
    }

    /// <summary>Highlights the rows of the layers selected on the canvas.</summary>
    private void ShowSelection(DesignViewModel model)
    {
        _showingSelection = true;
        try
        {
            // One update for the whole selection, not one per row.
            LayerList.Selection.BeginBatchUpdate();
            try
            {
                LayerList.Selection.Clear();
                foreach (var row in model.SelectedLayers)
                {
                    LayerList.Selection.Select(model.Layers.IndexOf(row));
                }
            }
            finally
            {
                LayerList.Selection.EndBatchUpdate();
            }

            if (model.SelectedLayers.Count > 0)
            {
                LayerList.ScrollIntoView(model.SelectedLayers[0]);
            }
        }
        finally
        {
            _showingSelection = false;
        }
    }

    private void OnPropertyKey(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            Model?.CommitProperties();
            e.Handled = true;
        }
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        // Typing in a box is typing, not shortcuts.
        if (Model is not { } model || e.Source is TextBox || TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is TextBox)
        {
            return;
        }

        // In the node panel, keys are the panel's own (Shift+A, Delete, Ctrl+G… act on nodes, not layers).
        if (e.Source is Avalonia.Visual source && (source is NodeGraph || source.FindAncestorOfType<NodeEditorView>() is not null))
        {
            return;
        }

        var ctrl = e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.KeyModifiers.HasFlag(KeyModifiers.Meta);
        var shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        var alt = e.KeyModifiers.HasFlag(KeyModifiers.Alt);
        var step = shift ? BigNudge : Nudge;
        e.Handled = true;
        switch (e.Key)
        {
            case Key.H or Key.V when !ctrl && shift:
                (alt ? model.ReflectCopyCommand : model.FlipCommand).Execute(e.Key == Key.H ? ReflectAcross.LeftRight : ReflectAcross.TopBottom);
                break;
            case Key.V when !ctrl: model.UseToolCommand.Execute(DesignTool.Select); break;
            case Key.M when !ctrl && shift: model.ToggleSymmetryCommand.Execute(null); break;
            case Key.M when !ctrl: model.UseToolCommand.Execute(DesignTool.Rectangle); break;
            case Key.L when !ctrl: model.UseToolCommand.Execute(DesignTool.Ellipse); break;
            case Key.F when !ctrl: model.UseToolCommand.Execute(DesignTool.ArtFrame); break;
            case Key.T when !ctrl: model.UseToolCommand.Execute(DesignTool.Text); break;
            case Key.P when ctrl && shift: model.PlaceCommand.Execute(null); break;
            case Key.P when !ctrl: model.UseToolCommand.Execute(DesignTool.Pen); break;
            case Key.OemPlus or Key.Add when !ctrl: model.UseToolCommand.Execute(DesignTool.AddAnchor); break;
            case Key.OemMinus or Key.Subtract when !ctrl: model.UseToolCommand.Execute(DesignTool.DeleteAnchor); break;
            case Key.C when !ctrl && shift: model.UseToolCommand.Execute(DesignTool.AnchorPoint); break;
            case Key.C when !ctrl: model.UseToolCommand.Execute(DesignTool.Scissors); break;
            case Key.A when !ctrl: model.UseToolCommand.Execute(DesignTool.DirectSelect); break;
            case Key.G when !ctrl: model.UseToolCommand.Execute(DesignTool.Gradient); break;
            case Key.O when ctrl && shift: model.CreateOutlinesCommand.Execute(null); break;
            case Key.Enter or Key.Return: model.FinishPen(); break;
            case Key.D7 or Key.NumPad7 when ctrl && alt: model.ReleaseClippingMaskCommand.Execute(null); break;
            case Key.D7 or Key.NumPad7 when ctrl: model.MakeClippingMaskCommand.Execute(null); break;
            case Key.Delete or Key.Back: model.DeleteSelectionCommand.Execute(null); break;
            case Key.Left: model.Nudge(-step, 0); break;
            case Key.Right: model.Nudge(step, 0); break;
            case Key.Up: model.Nudge(0, -step); break;
            case Key.Down: model.Nudge(0, step); break;
            case Key.Escape: model.Escape(); break;
            case Key.G when ctrl && shift: model.UngroupCommand.Execute(null); break;
            case Key.G when ctrl: model.GroupCommand.Execute(null); break;
            case Key.OemCloseBrackets when ctrl && shift: model.BringToFrontCommand.Execute(null); break;
            case Key.OemCloseBrackets when ctrl: model.BringForwardCommand.Execute(null); break;
            case Key.OemOpenBrackets when ctrl && shift: model.SendToBackCommand.Execute(null); break;
            case Key.OemOpenBrackets when ctrl: model.SendBackwardCommand.Execute(null); break;
            case Key.A when ctrl: model.SelectAllCommand.Execute(null); break;
            case Key.J when ctrl: model.JoinCommand.Execute(null); break;
            case Key.X when ctrl: model.CutLayersCommand.Execute(null); break;
            case Key.C when ctrl: model.CopyLayersCommand.Execute(null); break;
            case Key.V when ctrl: model.PasteLayersCommand.Execute(null); break;
            case Key.D when ctrl: model.DuplicateCommand.Execute(null); break;
            case Key.F2: model.RenameCommand.Execute(null); break;
            case Key.D0 or Key.NumPad0 when ctrl: Canvas.FitCard(); break;
            case Key.OemPlus or Key.Add when ctrl: Canvas.ZoomBy(1.25); break;
            case Key.OemMinus or Key.Subtract when ctrl: Canvas.ZoomBy(0.8); break;
            default: e.Handled = false; break;
        }
    }

    // Listens to the box itself: if the drag's own edits take the box off the panel, its last event doesn't reach here.
    private void MergeWhileDragged(object? source)
    {
        if (source is not NumberBox box || Model?.Owner is not { } project)
        {
            return;
        }

        project.BeginMergedEdits();
        box.ScrubEnded += Ended;

        void Ended(object? sender, RoutedEventArgs e)
        {
            box.ScrubEnded -= Ended;
            project.EndMergedEdits();
        }
    }
}
