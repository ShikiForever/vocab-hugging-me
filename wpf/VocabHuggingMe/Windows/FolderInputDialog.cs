using System.Windows;
using System.Windows.Controls;
using Button = System.Windows.Controls.Button;
using Orientation = System.Windows.Controls.Orientation;
using TextBox = System.Windows.Controls.TextBox;

namespace VocabHuggingMe.Windows;

public sealed class FolderInputDialog : Window
{
    private readonly TextBox _input;
    public string FolderName => _input.Text;

    public FolderInputDialog()
    {
        Title = "新建收藏夹";
        Width = 300;
        Height = 148;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        ResizeMode = ResizeMode.NoResize;
        Topmost = true;

        var sp = new StackPanel { Margin = new Thickness(16) };
        sp.Children.Add(new TextBlock { Text = "输入收藏夹名称：", Margin = new Thickness(0, 0, 0, 8) });
        _input = new TextBox { Margin = new Thickness(0, 0, 0, 12) };
        sp.Children.Add(_input);

        var btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = System.Windows.HorizontalAlignment.Right };
        var ok = new Button { Content = "确定", Width = 68, IsDefault = true, Margin = new Thickness(0, 0, 8, 0) };
        var cancel = new Button { Content = "取消", Width = 68, IsCancel = true };
        ok.Click += (_, _) => { DialogResult = true; Close(); };
        btns.Children.Add(ok);
        btns.Children.Add(cancel);
        sp.Children.Add(btns);

        Content = sp;
        Loaded += (_, _) => _input.Focus();
    }
}
