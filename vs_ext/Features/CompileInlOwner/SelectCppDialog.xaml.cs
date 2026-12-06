using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using Microsoft.VisualStudio.PlatformUI;

namespace CompileExtension.Features.CompileInlOwner
{
    public partial class SelectCppDialog : DialogWindow
    {
        private readonly ObservableCollection<CandidateItemViewModel> items;
        private readonly ICollectionView itemsView;

        public SelectCppDialog(string targetInlPath, IReadOnlyList<InlOwnerCandidate> candidates)
        {
            InitializeComponent();

            var inlName = Path.GetFileName(targetInlPath);
            HeaderText.Text = $"{inlName} を include している .cpp が {candidates.Count} 件見つかりました。コンパイルするファイルを選択してください（ダブルクリックで単体実行）。";

            items = new ObservableCollection<CandidateItemViewModel>(
                candidates.Select((c, index) => new CandidateItemViewModel(c, isSelected: index == 0)));

            itemsView = CollectionViewSource.GetDefaultView(items);
            itemsView.Filter = FilterPredicate;
            CandidateListView.ItemsSource = itemsView;

            foreach (var item in items)
            {
                item.PropertyChanged += Item_PropertyChanged;
            }

            UpdateCompileButtonState();
            Loaded += (s, e) => FilterTextBox.Focus();
        }

        public IReadOnlyList<string> SelectedCppPaths { get; private set; } = Array.Empty<string>();

        private bool FilterPredicate(object obj)
        {
            var filter = FilterTextBox.Text?.Trim();
            if (string.IsNullOrEmpty(filter))
            {
                return true;
            }

            if (obj is CandidateItemViewModel item)
            {
                return item.FileName.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0
                    || item.ProjectName.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0
                    || item.IncludeDescription.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0
                    || item.FullPath.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0;
            }

            return true;
        }

        private void FilterTextBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            itemsView.Refresh();
            UpdateCompileButtonState();
        }

        private void Item_PropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(CandidateItemViewModel.IsSelected))
            {
                UpdateCompileButtonState();
            }
        }

        private void UpdateCompileButtonState()
        {
            var selectedCount = items.Count(i => i.IsSelected);
            CompileButton.IsEnabled = selectedCount > 0;
            CompileButton.Content = selectedCount > 0 ? $"コンパイル ({selectedCount})" : "コンパイル";
        }

        private void SelectAllButton_Click(object sender, RoutedEventArgs e)
        {
            foreach (CandidateItemViewModel item in itemsView)
            {
                item.IsSelected = true;
            }
        }

        private void DeselectAllButton_Click(object sender, RoutedEventArgs e)
        {
            foreach (CandidateItemViewModel item in itemsView)
            {
                item.IsSelected = false;
            }
        }

        private void CandidateListView_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (CandidateListView.SelectedItem is CandidateItemViewModel item)
            {
                SelectedCppPaths = new[] { item.FullPath };
                DialogResult = true;
                Close();
            }
        }

        private void CompileButton_Click(object sender, RoutedEventArgs e)
        {
            SelectedCppPaths = items
                .Where(i => i.IsSelected)
                .Select(i => i.FullPath)
                .ToList();

            if (SelectedCppPaths.Count == 0)
            {
                return;
            }

            DialogResult = true;
            Close();
        }

        private void CancelButton_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }

        private sealed class CandidateItemViewModel : INotifyPropertyChanged
        {
            private bool isSelected;

            public CandidateItemViewModel(InlOwnerCandidate candidate, bool isSelected)
            {
                Candidate = candidate;
                this.isSelected = isSelected;
            }

            public InlOwnerCandidate Candidate { get; }
            public string FileName => Candidate.FileName;
            public string ProjectName => Candidate.ProjectName;
            public string IncludeDescription => Candidate.IncludeDescription;
            public string FullPath => Candidate.CppFilePath;

            public bool IsSelected
            {
                get => isSelected;
                set
                {
                    if (isSelected != value)
                    {
                        isSelected = value;
                        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsSelected)));
                    }
                }
            }

            public event PropertyChangedEventHandler PropertyChanged;
        }
    }
}
