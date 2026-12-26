using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Automation;
using Microsoft.Win32;

namespace Next {
internal sealed class AccountWindow:Window {
    readonly bool save;
    readonly AccountArchive archive;
    readonly PasswordBox password=new PasswordBox(),confirm=new PasswordBox();
    readonly TextBlock status=new TextBlock{TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,12,0,6),Foreground=Brushes.Salmon};
    readonly Button submit=new Button{MinWidth=150,Height=36,IsDefault=true};
    readonly string file;
    string restored;
    bool working;
    internal static string L(string ru,string en)=>Lang.Code=="ru"?ru:en;
    static void Label(StackPanel stack,string value,int size=14){
        stack.Children.Add(new TextBlock{Text=value,FontSize=size,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,6,0,8),Foreground=Brushes.WhiteSmoke});
    }
    AccountWindow(Window owner,int slot,bool write,string path){
        save=write;file=path;archive=new AccountArchive(Session.Local,slot);
        Owner=owner;WindowStartupLocation=WindowStartupLocation.CenterOwner;Width=480;SizeToContent=SizeToContent.Height;
        ResizeMode=ResizeMode.NoResize;ShowInTaskbar=false;Background=new SolidColorBrush(Color.FromRgb(22,27,34));FontSize=14;
        Title=save?L("Резервная копия аккаунта","Account backup"):L("Восстановить аккаунт","Restore account");
        var panel=new StackPanel{Margin=new Thickness(24,16,24,24)};Content=panel;
        Label(panel,Title,21);
        Label(panel,save?L("Сохраните файл отдельно от пароля. Файл содержит ключ, ник и настройки профиля. Пароль восстановить нельзя.","Keep the file and password separate. It includes your key, name and profile preferences. Lost passwords cannot be recovered."):
            L("Используйте только свой файл .sf3account. Другой аккаунт не будет заменён.","Use your own .sf3account file. A different account will not be overwritten."));
        foreach(var field in new[]{password,confirm}){
            if(field==confirm&&!save)break;
            string label=field==password?L("Пароль от 12 символов","Password (12 or more characters)"):L("Повторите пароль","Repeat password");
            Label(panel,label);AutomationProperties.SetName(field,label);field.MaxLength=256;field.Padding=new Thickness(8);panel.Children.Add(field);
        }
        panel.Children.Add(status);
        var buttons=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};
        var cancel=new Button{Content=L("Отмена","Cancel"),IsCancel=true,Width=100,Height=36,Margin=new Thickness(0,0,10,0)};
        submit.Content=save?L("Сохранить","Back up"):L("Восстановить","Restore");
        submit.Background=new SolidColorBrush(Color.FromRgb(234,197,79));submit.Foreground=Brushes.Black;
        buttons.Children.Add(cancel);buttons.Children.Add(submit);panel.Children.Add(buttons);
        Closing+=(s,e)=>{if(working)e.Cancel=true;};
        ContentRendered+=(s,e)=>password.Focus();
        submit.Click+=async(s,e)=>{
            var pass=password.Password;
            if(pass.Length<12||string.IsNullOrWhiteSpace(pass)){status.Text=L("Нужно не менее 12 символов.","Use 12 or more characters.");return;}
            if(save&&pass!=confirm.Password){status.Text=L("Пароли не совпадают.","Passwords do not match.");return;}
            working=true;panel.IsEnabled=false;status.Text=L("Обработка файла…","Processing…");
            try{
                restored=await Task.Run(()=>{if(!save)return archive.Restore(file,pass);archive.Export(file,pass);return "";});
                working=false;DialogResult=true;
            }catch(AccountArchive.OtherProfile){
                status.Text=L("Этот профиль занят другим аккаунтом. Выберите чистый профиль Windows.","Another account already uses this profile. Use a fresh Windows profile.");
            }catch(Exception err)when(err is IOException||err is InvalidDataException||err is UnauthorizedAccessException||
                  err is ArgumentException||err is System.Security.Cryptography.CryptographicException||err is FormatException){
                status.Text=save?L("Войдите в чат и выберите новое имя файла с доступом на запись.","Sign in and select a new writable file."):
                     L("Проверьте пароль, файл и доступ к папке профиля.","Check the password, file and permissions for the profile folder.");
            }finally{working=false;panel.IsEnabled=true;password.Clear();confirm.Clear();}
        };
    }
    internal static string Run(Window owner,int slot,bool save){
        if(slot<1||slot>9)return null;
        FileDialog select=save?(FileDialog)new SaveFileDialog{FileName="SF3-Next-"+DateTime.Now.ToString("yyyyMMdd-HHmmss"),OverwritePrompt=false}:new OpenFileDialog{CheckFileExists=true};
        select.Filter="SF3 Next (*.sf3account)|*.sf3account";select.DefaultExt=".sf3account";select.AddExtension=true;
        if(select.ShowDialog(owner)!=true)return null;
        if(save&&File.Exists(select.FileName)){MessageBox.Show(owner,L("Выберите новое имя. Старая копия сохранена.","Choose a new file name. Your old backup has been kept."),"SF3 Next");return null;}
        var dialog=new AccountWindow(owner,slot,save,select.FileName);
        if(dialog.ShowDialog()!=true)return null;
        if(save)MessageBox.Show(owner,L("Копия сохранена. Никому не передавайте файл и пароль.","Backup saved. Keep your file and password private."),"SF3 Next");
        return dialog.restored;
    }
}
internal sealed partial class Shell {
    void InitAccountTools(){
        Q<StackPanel>("NetworkPlaceholder").Children.Add(BuildNetworkDiagnostics());
        B("BackupAccount").Content=AccountWindow.L("Сохранить копию","Back up account");
        B("RecoverAccount").Content=AccountWindow.L("Восстановить","Restore");
        T("AccountHeading").Text=AccountWindow.L("Аккаунт","Account");
        T("AccountHint").Text=AccountWindow.L("Сохраните ключ перед переустановкой Windows. На новом ПК восстановите его до создания аккаунта.","Back up before reinstalling Windows. Restore on the new PC before creating an account.");
        On("BackupAccount",()=>{
            if(!Normal||account<1||!SetupIdle()||!connected){MessageBox.Show(this,AccountWindow.L("Сначала войдите в чат и завершите поиск или бой.","Sign in to chat and finish any match or search first."),"SF3 Next");return;}
            AccountWindow.Run(this,account,true);
        });
        On("RecoverAccount",()=>{
            if(!Normal||account<1||!SetupIdle()||wire!=null){
                MessageBox.Show(this,AccountWindow.L("Восстановление доступно до создания аккаунта на новом ПК или при утрате ключа. Активный аккаунт сохранён.","Restore on a new PC before creating an account, or when your key is missing. Your active account has been kept."),"SF3 Next");return;
            }
            if(AccountWindow.Run(this,account,false)!=null)
                MessageBox.Show(this,AccountWindow.L("Аккаунт восстановлен. Перезапустите клиент.","Account restored. Restart the client."),"SF3 Next");
        });
    }
}
}