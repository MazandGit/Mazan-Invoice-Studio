using System;
using System.Windows.Controls;
namespace MazandashtInvoiceStudio
{
    public class WorkspaceView:UserControl
    {
        public string Caption {get;set;}="";
        public event EventHandler Closed;
        public virtual bool CanClose()=>true;
        public void Close()=>Closed?.Invoke(this,EventArgs.Empty);
    }
}
