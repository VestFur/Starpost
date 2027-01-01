using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Threading.Tasks;

namespace Starpost {
sealed partial class MainWindow {
    static string CacheSize(long bytes) {
        if(bytes>=1073741824L)return ((double)bytes/1073741824.0).ToString("0.00",CultureInfo.InvariantCulture)+" GiB";
        if(bytes>=1048576L)return ((double)bytes/1048576.0).ToString("0.0",CultureInfo.InvariantCulture)+" MiB";
        if(bytes>=1024L)return ((double)bytes/1024.0).ToString("0.0",CultureInfo.InvariantCulture)+" KiB";
        return bytes.ToString(CultureInfo.InvariantCulture)+" B";
    }
    async void CacheCleanupDialog() {
        if(work!=null||AppUpdates.IsDownloading) { Notice("当前有任务正在进行","请等待下载、同步或安装任务结束后，再清理临时文件与更新缓存。"); return; }
        string root=GameRoot;
        DialogStart("清理临时文件与更新缓存","正在检查可清理的临时文件，请稍候。");
        List<CacheEntry> items;
        try{items=await Task.Run(()=>CacheCleaner.Scan(root));}
        catch{Notice("检查未完成","未能完成临时文件检查，请稍后重试。");return;}
        if(work!=null||AppUpdates.IsDownloading||GameRoot!=root){Notice("当前有任务正在进行","状态已经变化，请稍后重新打开清理页面。");return;}
        long total=0;foreach(CacheEntry x in items)total+=x.Bytes;
        DialogStart("清理临时文件与更新缓存","清理 Starpost 下载目录中未完成的下载片段（.part）以及超过一天的更新安装包缓存。正在使用的文件会跳过；已完成的游戏资源、模组、存档与配置不会被删除。");
        Add(Dialog,Copy(I18n.T("可清理：")+items.Count+I18n.T(" 项，共 ")+CacheSize(total),15,"#F6F8FF",true));
        int shown=0;
        foreach(CacheEntry x in items) {
            if(shown>=10) { Add(Dialog,Copy(I18n.T("另有 ")+(items.Count-shown)+I18n.T(" 项未列出。"),12,"#A9BFD9")); break; }
            Add(Dialog,Copy(I18n.T(x.Kind=="updates"?"更新缓存  ·  ":"下载片段  ·  ")+x.Detail+"  ·  "+CacheSize(x.Bytes),13,"#C3D0E8"));
            shown++;
        }
        if(items.Count==0)Add(Dialog,Copy(I18n.T("没有可清理的临时文件。"),14,"#C3D0E8"));
        var clean=ActionButton("清理所选",async ()=>{
            Dismiss();
            CacheCleanResult r;
            try{r=await Task.Run(()=>CacheCleaner.Remove(items,root));}
            catch{Notice("清理未完成","清理时发生错误，请稍后重试。");RefreshUI();return;}
            string text=I18n.T("已移除 ")+r.Removed+I18n.T(" 项，释放 ")+CacheSize(r.Bytes)+I18n.T("。")+(r.Failed>0?I18n.T(" 有 ")+r.Failed+I18n.T(" 项正在使用、已经变化或无权删除，已跳过。"):"");
            Notice("清理完成",text);
            RefreshUI();
        },true);
        clean.IsEnabled=items.Count>0;
        DialogActions(ActionButton("关闭",Dismiss),clean);
    }
}
}
