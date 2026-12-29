param([Parameter(Mandatory)][string]$Research)
$ErrorActionPreference = 'Stop'
# Offline export inventory only. Nothing here loads a game module.
Add-Type -TypeDefinition @'
using System;
using System.IO;
using System.Xml;
using System.Linq;
using System.Text;
using System.Collections.Generic;
public static class Inventory {
    public static void Check(string xml, byte[] pe) {
        byte[] raw = File.ReadAllBytes(Path.ChangeExtension(xml, "bytes"));
        var counts = new Dictionary<string,int>();
        var sections = new List<string>();
        var names = new HashSet<string>();
        var settings = new XmlReaderSettings { DtdProcessing=DtdProcessing.Ignore, XmlResolver=null };
        int offset=BitConverter.ToInt32(pe,60), length=0, compare=0;
        int table=offset+24+BitConverter.ToUInt16(pe,offset+20);
        if (BitConverter.ToUInt16(pe,offset+4)!=0x8664 || BitConverter.ToUInt16(pe,offset+24)!=0x20b)
            throw new InvalidDataException("Expected AMD64 PE32+");
        string section="";
        using (var reader = XmlReader.Create(xml,settings)) {
            while(reader.Read()) {
                if(reader.NodeType!=XmlNodeType.Element) continue;
                string tag=reader.Name;
                if(!counts.ContainsKey(tag)) counts[tag]=0;
                counts[tag]++;
                string name=reader["NAME"]??"";
                if (tag=="MEMORY_SECTION") {
                    section=name;
                    sections.Add(name+" "+reader["PERMISSIONS"]);
                    length=Convert.ToInt32(reader["LENGTH"],16);
                }
                if (tag=="MEMORY_CONTENTS") {
                    int start=Convert.ToInt32(reader["FILE_OFFSET"],16);
                    if(start<0 || length>raw.Length-start) throw new InvalidDataException(section);
                    if(section==".text") {
                        for(int i=0;i<BitConverter.ToUInt16(pe,offset+6);i++){
                            int entry=table+i*40;
                            if(Encoding.ASCII.GetString(pe,entry,8).TrimEnd('\0')!=section) continue;
                            int src=BitConverter.ToInt32(pe,entry+20);
                            compare=Math.Min(length,BitConverter.ToInt32(pe,entry+16));
                            for(int j=0;j<compare;j++) if(raw[start+j]!=pe[src+j]) throw new InvalidDataException(".text differs");
                        }
                    }
                }
                if (new[]{"CUserCmd","ClientMode","PaintTraverse","LockCursor","CreateMove","RecvProp"}.Any(k=>name.Contains(k)))
                    names.Add(tag+"/"+name);
            }
        }
        if(compare==0) throw new InvalidDataException("No .text");
        Console.WriteLine(Path.GetFileName(xml)+" verified .text bytes="+compare+" | "+String.Join(", ",sections));
        Console.WriteLine(String.Join(" ",counts.Select(k=>k.Key+"="+k.Value)));
        Console.WriteLine("Named candidates: "+String.Join(" ",names.Take(15)));
    }
}
'@
foreach($zip in Get-ChildItem -LiteralPath $Research -Filter '*.zip'){
    $archive=[IO.Compression.ZipFile]::OpenRead($zip.FullName)
    try {
        foreach($entry in $archive.Entries){
            if($entry.FullName -notmatch '^bin/x64/(client|vgui2|vguimatsurface|engine|server)\.dll$'){continue}
            $name=$Matches[1]
            $stream=$entry.Open()
            $data=[IO.MemoryStream]::new()
            try { $stream.CopyTo($data) } finally { $stream.Dispose() }
            $data.Position=0
            Write-Output "$name $((Get-FileHash -InputStream $data).Hash)"
            if($name -eq 'client'){$name='client64'}
            if($name -notin 'server','engine'){
                [Inventory]::Check((Join-Path $Research "$name.dll.xml"),$data.ToArray())
            }
            $data.Dispose()
        }
    } finally { $archive.Dispose() }
}
