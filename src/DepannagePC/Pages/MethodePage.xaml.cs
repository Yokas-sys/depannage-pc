using System.Windows;
using System.Windows.Controls;
using DepannagePC.Services;

namespace DepannagePC.Pages;

/// <summary>Critères, sources et limites des conseils. Ce texte décrit le code : le modifier quand un critère change.</summary>
public partial class MethodePage : UserControl
{
    public MethodePage()
    {
        InitializeComponent();
        Liste.ItemsSource = Sources.Toutes;
    }

    private void Ouvrir_Click(object s, RoutedEventArgs e)
    {
        if (s is Button { DataContext: Source { Adresse: { } adresse } }) Liens.Ouvrir(adresse);
    }
}
