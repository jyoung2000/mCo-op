namespace MCoop;

internal static class RuntimeTheme
{
    // Seed only our private runtime, preserving all existing player preferences.
    internal static void Seed(string data)
    {
        var dir = Path.Combine(data, "themes", "mcoop");
        Installer.CheckDirectory(dir);
        Directory.CreateDirectory(dir);
        static void Create(string path, string text)
        {
            if (File.Exists(path)) return;
            using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
            using var output = new StreamWriter(stream);
            output.WriteLine(text);
        }
        Create(Path.Combine(dir, "theme.json"), """
            {"name":"MCo-op","widgets":"Fusion","colors":{
              "Window":"#29282f","WindowText":"#fff9e8","Base":"#19191e","AlternateBase":"#302f35",
              "ToolTipBase":"#18171a","ToolTipText":"#fff9e8","Text":"#fff9e8","Button":"#54555e",
              "ButtonText":"#fff9e8","BrightText":"#ffe28d","Link":"#9ecfff","Highlight":"#40772c",
              "HighlightedText":"#ffffff","fadeColor":"#35343a","fadeAmount":0.5}}
            """);
        Create(Path.Combine(dir, "themeStyle.css"), """
            QDialog,QWizard,QMainWindow { background:#29282f; color:#fff9e8; }
            QPushButton { background:#495666; color:#fff9e8; padding:6px 10px; border:2px outset #868590; }
            QPushButton:default,LoginWizardPage QPushButton { background:#40772c; border-color:#74975a; }
            QPushButton:hover { background:#486f8b; border-color:#ffe28d; }
            QPushButton:disabled { color:#aaaab5; background:#404049; }
            QLineEdit,QListView,QTreeView { background:#19191e; color:#fff9e8; border:2px inset #514f57; }
            QProgressBar::chunk { background:#74ab4c; }
            """);
        Create(Path.Combine(data, "prismlauncher.cfg"), """
            [General]
            Language=en_US
            IconTheme=flat_white
            ApplicationTheme=mcoop
            AutomaticJavaSwitch=true
            AutomaticJavaDownload=true
            UserAskedAboutAutomaticJavaDownload=true
            QuitAfterGameStop=true
            ShowConsole=false
            """);
    }
}
