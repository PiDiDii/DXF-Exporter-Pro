using System.Globalization;
using System.Text;

namespace InventorDxfExporter.Core;

/// <summary>Pure DXF text processing; contains no Inventor/COM dependencies.</summary>
public sealed class DxfProcessor
{
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;
    public const double RowLabelGutterWidth = 700;
    public const double RowLabelTextHeight = 35;
    public const double RowLabelLineGap = 100;
    public const double CenterLabelMaxHeight = 17.5;
    public const double PartNumberLabelGap = 150;

    public DxfProcessResult Process(string inputPath, string outputPath, DxfProcessOptions options)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(inputPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(outputPath);
        ArgumentNullException.ThrowIfNull(options);
        if (!File.Exists(inputPath)) throw new FileNotFoundException("Không tìm thấy DXF đầu vào.", inputPath);
        var lines = File.ReadAllLines(inputPath, DxfEncoding()).ToList();
        RemoveLayers(lines, options.ExcludedLayers);
        int bends = 0;
        if (options.BendMode == "Chỉ đánh dấu 2 đầu") bends = ConvertBendLinesToEndMarks(lines, options);
        ApplyLayerColors(lines, options.LayerColors);
        if (options.AddInfoText)
            throw new ArgumentException("Cần ExportItem để chèn TEXT. Dùng overload Process(inputPath, outputPath, options, item).", nameof(options));
        bool valid = ValidateDxfLines(lines);
        if (!valid) throw new InvalidDataException("DXF không hợp lệ sau khi xử lý.");
        WriteAtomically(outputPath, lines);
        return new DxfProcessResult(bends, 0, valid);
    }

    public DxfProcessResult Process(string inputPath, string outputPath, DxfProcessOptions options, ExportItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentException.ThrowIfNullOrWhiteSpace(inputPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(outputPath);
        ArgumentNullException.ThrowIfNull(options);
        if (!File.Exists(inputPath)) throw new FileNotFoundException("Không tìm thấy DXF đầu vào.", inputPath);
        var lines = File.ReadAllLines(inputPath, DxfEncoding()).ToList();
        RemoveLayers(lines, options.ExcludedLayers);
        int bends = options.BendMode == "Chỉ đánh dấu 2 đầu" ? ConvertBendLinesToEndMarks(lines, options) : 0;
        int texts = 0;
        if (options.AddInfoText && options.ExcludedLayers?.Contains("DXF_INFO", StringComparer.OrdinalIgnoreCase) != true)
        {
            AddInfoTextToDxf(lines, item, options.TextAlignment, options.TextHeight, options.TextLineGap, options.TextYOffset);
            texts = 4;
        }
        ApplyLayerColors(lines, options.LayerColors);
        bool valid = ValidateDxfLines(lines);
        if (!valid) throw new InvalidDataException("DXF không hợp lệ sau khi xử lý.");
        WriteAtomically(outputPath, lines);
        return new DxfProcessResult(bends, texts, valid);
    }

    public bool Validate(string filePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        return File.Exists(filePath) && ValidateDxfLines(File.ReadAllLines(filePath, DxfEncoding()));
    }

    public static Encoding DxfEncoding() => Encoding.Latin1;

    public static int RemoveLayers(List<string> lines, IEnumerable<string>? layerNames)
    {
        ArgumentNullException.ThrowIfNull(lines);
        if (layerNames is null)
            return 0;

        var excludedLayers = new HashSet<string>(layerNames, StringComparer.OrdinalIgnoreCase);
        if (excludedLayers.Count == 0)
            return 0;

        var removedEntities = RemoveEntitiesFromSection(lines, "ENTITIES", excludedLayers)
            + RemoveEntitiesFromSection(lines, "BLOCKS", excludedLayers);
        RemoveLayerTableRecords(lines, excludedLayers);
        return removedEntities;
    }

    private static int RemoveEntitiesFromSection(
        List<string> lines,
        string sectionName,
        HashSet<string> excludedLayers)
    {
        var sectionStart = -1;
        var sectionEnd = -1;
        for (var index = 0; index < lines.Count - 3; index += 2)
        {
            if (lines[index].Trim() == "0"
                && lines[index + 1].Trim().Equals("SECTION", StringComparison.OrdinalIgnoreCase)
                && lines[index + 2].Trim() == "2"
                && lines[index + 3].Trim().Equals(sectionName, StringComparison.OrdinalIgnoreCase))
            {
                sectionStart = index + 4;
                for (var end = sectionStart; end < lines.Count - 1; end += 2)
                {
                    if (lines[end].Trim() == "0"
                        && lines[end + 1].Trim().Equals("ENDSEC", StringComparison.OrdinalIgnoreCase))
                    {
                        sectionEnd = end;
                        break;
                    }
                }
                break;
            }
        }

        if (sectionStart < 0 || sectionEnd < 0)
            return 0;

        var rangesToRemove = new List<(int Start, int Length)>();
        var entityStart = -1;
        var entityLayer = string.Empty;
        for (var index = sectionStart; index <= sectionEnd; index += 2)
        {
            var isEntityStart = index < sectionEnd
                && lines[index].Trim() == "0";
            if (entityStart >= 0 && (isEntityStart || index == sectionEnd))
            {
                if (excludedLayers.Contains(entityLayer))
                    rangesToRemove.Add((entityStart, index - entityStart));
                entityStart = -1;
                entityLayer = string.Empty;
            }

            if (!isEntityStart)
                continue;

            entityStart = index;
            var entityType = lines[index + 1].Trim();
            if (entityType.Equals("ENDSEC", StringComparison.OrdinalIgnoreCase))
            {
                entityStart = -1;
                break;
            }
            if (entityType.Equals("BLOCK", StringComparison.OrdinalIgnoreCase)
                || entityType.Equals("ENDBLK", StringComparison.OrdinalIgnoreCase))
            {
                entityStart = -1;
                continue;
            }

            for (var property = index + 2; property < sectionEnd; property += 2)
            {
                if (lines[property].Trim() == "0")
                    break;
                if (lines[property].Trim() == "8")
                    entityLayer = lines[property + 1].Trim();
            }
        }

        for (var index = rangesToRemove.Count - 1; index >= 0; index--)
        {
            var range = rangesToRemove[index];
            lines.RemoveRange(range.Start, range.Length);
        }

        return rangesToRemove.Count;
    }

    private static void RemoveLayerTableRecords(List<string> lines, HashSet<string> excludedLayers)
    {
        for (var section = 0; section < lines.Count - 3; section += 2)
        {
            if (lines[section].Trim() != "0"
                || !lines[section + 1].Trim().Equals("SECTION", StringComparison.OrdinalIgnoreCase)
                || lines[section + 2].Trim() != "2"
                || !lines[section + 3].Trim().Equals("TABLES", StringComparison.OrdinalIgnoreCase))
                continue;

            var sectionEnd = section + 4;
            while (sectionEnd < lines.Count - 1
                && !(lines[sectionEnd].Trim() == "0"
                    && lines[sectionEnd + 1].Trim().Equals("ENDSEC", StringComparison.OrdinalIgnoreCase)))
                sectionEnd += 2;

            for (var table = section + 4; table < sectionEnd - 3; table += 2)
            {
                if (lines[table].Trim() != "0"
                    || !lines[table + 1].Trim().Equals("TABLE", StringComparison.OrdinalIgnoreCase)
                    || lines[table + 2].Trim() != "2"
                    || !lines[table + 3].Trim().Equals("LAYER", StringComparison.OrdinalIgnoreCase))
                    continue;

                var tableEnd = table + 4;
                while (tableEnd < sectionEnd - 1
                    && !(lines[tableEnd].Trim() == "0"
                        && lines[tableEnd + 1].Trim().Equals("ENDTAB", StringComparison.OrdinalIgnoreCase)))
                    tableEnd += 2;

                var recordsToRemove = new List<(int Start, int Length)>();
                var recordStart = -1;
                var recordName = string.Empty;
                for (var index = table + 4; index <= tableEnd; index += 2)
                {
                    var isRecordStart = index < tableEnd && lines[index].Trim() == "0";
                    if (recordStart >= 0 && (isRecordStart || index == tableEnd))
                    {
                        if (excludedLayers.Contains(recordName))
                            recordsToRemove.Add((recordStart, index - recordStart));
                        recordStart = -1;
                        recordName = string.Empty;
                    }

                    if (!isRecordStart)
                        continue;

                    recordStart = index;
                    if (!lines[index + 1].Trim().Equals("LAYER", StringComparison.OrdinalIgnoreCase))
                    {
                        recordStart = -1;
                        continue;
                    }

                    for (var property = index + 2; property < tableEnd; property += 2)
                    {
                        if (lines[property].Trim() == "0")
                            break;
                        if (lines[property].Trim() == "2")
                            recordName = lines[property + 1].Trim();
                    }
                }

                for (var index = recordsToRemove.Count - 1; index >= 0; index--)
                {
                    var range = recordsToRemove[index];
                    lines.RemoveRange(range.Start, range.Length);
                }

                if (recordsToRemove.Count > 0)
                    UpdateLayerTableRecordCount(lines, table, tableEnd, recordsToRemove.Count);

                return;
            }
        }
    }

    private static void UpdateLayerTableRecordCount(List<string> lines, int tableStart, int tableEnd, int removedCount)
    {
        for (var index = tableStart + 4; index < tableEnd - removedCount * 2; index += 2)
        {
            if (lines[index].Trim() != "70")
                continue;
            if (int.TryParse(lines[index + 1].Trim(), NumberStyles.Integer, Invariant, out var count))
                lines[index + 1] = Math.Max(0, count - removedCount).ToString(Invariant);
            return;
        }
    }

    public static bool ValidateDxfLines(IList<string> lines)
    {
        if (lines.Count < 8 || lines.Count % 2 != 0) return false;

        bool entitiesSection = false, hasEntity = false, eof = false;
        string? activeSection = null;
        for (int i = 0; i < lines.Count; i += 2)
        {
            if (!int.TryParse(lines[i].Trim(), NumberStyles.Integer, Invariant, out var groupCode)
                || groupCode is < 0 or > 1071)
                return false;

            var value = lines[i + 1].Trim();
            if (groupCode == 0 && value.Equals("SECTION", StringComparison.OrdinalIgnoreCase))
            {
                if (activeSection is not null || i + 3 >= lines.Count
                    || !int.TryParse(lines[i + 2].Trim(), NumberStyles.Integer, Invariant, out var sectionCode)
                    || sectionCode != 2 || string.IsNullOrWhiteSpace(lines[i + 3]))
                    return false;

                activeSection = lines[i + 3].Trim();
                if (activeSection.Equals("ENTITIES", StringComparison.OrdinalIgnoreCase))
                    entitiesSection = true;
            }
            else if (groupCode == 0 && value.Equals("ENDSEC", StringComparison.OrdinalIgnoreCase))
            {
                if (activeSection is null) return false;
                activeSection = null;
            }
            else if (groupCode == 0 && value.Equals("EOF", StringComparison.OrdinalIgnoreCase))
            {
                if (activeSection is not null || i != lines.Count - 2) return false;
                eof = true;
            }
            else if (groupCode == 0
                && activeSection?.Equals("ENTITIES", StringComparison.OrdinalIgnoreCase) == true)
            {
                hasEntity = true;
            }

            if (eof && i != lines.Count - 2) return false;
        }

        return activeSection is null && entitiesSection && hasEntity && eof;
    }

    public static int ConvertBendLinesToEndMarks(List<string> lines, DxfProcessOptions options)
    {
        ArgumentNullException.ThrowIfNull(lines); ArgumentNullException.ThrowIfNull(options);
        int entStart = -1, entEnd = -1;
        for (int i = 0; i < lines.Count - 1; i += 2)
        {
            string code = lines[i].Trim(), value = lines[i + 1].Trim().ToUpperInvariant();
            if (entStart < 0 && code == "2" && value == "ENTITIES") entStart = i + 2;
            else if (entStart >= 0 && code == "0" && value == "ENDSEC") { entEnd = i; break; }
        }
        if (entStart < 0 || entEnd < 0) throw new InvalidDataException("Không tìm thấy ranh giới ENTITIES/ENDSEC.");
        var entities = new List<EntityRange>(); EntityRange? current = null;
        for (int i = entStart; i < entEnd; i += 2)
        {
            if (lines[i].Trim() != "0") continue;
            if (current != null) current.End = i;
            current = new EntityRange { Start = i, Type = lines[i + 1].Trim().ToUpperInvariant() }; entities.Add(current);
        }
        if (current != null) current.End = entEnd;
        var groups = new List<BendGroup>();
        foreach (var ent in entities)
        {
            if (ent.Type != "LINE") continue;
            string layer = ""; double x1=0,y1=0,x2=0,y2=0; bool a=false,b=false,c=false,d=false;
            for (int j=ent.Start+2;j<ent.End-1;j+=2)
            {
                string code=lines[j].Trim(), val=lines[j+1].Trim();
                if(code=="8") layer=val;
                else if(code=="10") a=double.TryParse(val,NumberStyles.Float,Invariant,out x1);
                else if(code=="20") b=double.TryParse(val,NumberStyles.Float,Invariant,out y1);
                else if(code=="11") c=double.TryParse(val,NumberStyles.Float,Invariant,out x2);
                else if(code=="21") d=double.TryParse(val,NumberStyles.Float,Invariant,out y2);
            }
            string layerUpper=layer.ToUpperInvariant(); if(layerUpper!="IV_BEND_UP"&&layerUpper!="IV_BEND_DOWN"||!(a&&b&&c&&d)) continue;
            double dx=x2-x1,dy=y2-y1,len=Math.Sqrt(dx*dx+dy*dy); if(len<0.000001) continue;
            double ux=dx/len,uy=dy/len;
            if(ux < -0.000000001 || (Math.Abs(ux)<=0.000000001&&uy<0)){ux=-ux;uy=-uy;}
            double nx=-uy,ny=ux,dist=x1*nx+y1*ny,t1=x1*ux+y1*uy,t2=x2*ux+y2*uy,lo=Math.Min(t1,t2),hi=Math.Max(t1,t2);
            var g=groups.FirstOrDefault(q=>q.Layer==layerUpper&&Math.Abs(q.Ux*uy-q.Uy*ux)<0.0001&&Math.Abs(q.D-dist)<0.05);
            if(g==null)
            {
                g=new BendGroup{Layer=layerUpper,Ux=ux,Uy=uy,D=dist,TMin=lo,TMax=hi};
                for(int j=ent.Start+2;j<ent.End-1;j+=2){string code=lines[j].Trim();if(code!="10"&&code!="11"&&code!="20"&&code!="21"&&code!="30"&&code!="31"&&code!="5"&&code!="330"){g.Template.Add(lines[j]);g.Template.Add(lines[j+1]);}}
                groups.Add(g);
            }
            else {g.TMin=Math.Min(g.TMin,lo);g.TMax=Math.Max(g.TMax,hi);}
            ent.Removed=true;
        }
        if(groups.Count==0)return 0;
        var result=lines.Take(entStart).ToList();
        foreach(var ent in entities) if(!ent.Removed) for(int k=ent.Start;k<ent.End;k++) result.Add(lines[k]);
        foreach(var g in groups)
        {
            bool up=g.Layer=="IV_BEND_UP";double tick=up?options.BendUpLen:options.BendDownLen,inset=up?options.BendUpInset:options.BendDownInset,total=g.TMax-g.TMin;
            if(total>=2*(inset+tick)+1){AddBendLine(result,g,g.TMin+inset,g.TMin+inset+tick);AddBendLine(result,g,g.TMax-inset-tick,g.TMax-inset);}
            else if(total-2*inset>0.1) AddBendLine(result,g,g.TMin+inset,g.TMax-inset);
            else AddBendLine(result,g,g.TMin,g.TMax);
        }
        result.AddRange(lines.Skip(entEnd));
        if(!ValidateDxfLines(result))throw new InvalidDataException("DXF không hợp lệ sau khi xử lý đường chấn.");
        lines.Clear();lines.AddRange(result);return groups.Count;
    }

    private static void AddBendLine(List<string> dest,BendGroup g,double t1,double t2)
    {
        double xa=-g.Uy*g.D+g.Ux*t1,ya=g.Ux*g.D+g.Uy*t1,xb=-g.Uy*g.D+g.Ux*t2,yb=g.Ux*g.D+g.Uy*t2;
        dest.AddRange(new[]{"0","LINE"});dest.AddRange(g.Template);
        dest.AddRange(new[]{"10",xa.ToString("0.####",Invariant),"20",ya.ToString("0.####",Invariant),"30","0","11",xb.ToString("0.####",Invariant),"21",yb.ToString("0.####",Invariant),"31","0"});
    }

    public static void AddInfoTextToDxf(List<string> lines,ExportItem item,string textAlignment,double textHeight,double textLineGap,double textYOffset)
    {
        ArgumentNullException.ThrowIfNull(lines);ArgumentNullException.ThrowIfNull(item);
        int entityEnd=-1;double minX=0,maxX=0,minY=0,maxY=0;bool hasX=false,hasY=false,inEntities=false;
        for(int i=0;i<lines.Count-1;i+=2)
        {
            string codeText=lines[i].Trim(),value=lines[i+1].Trim();if(!int.TryParse(codeText,out int code))continue;
            if(code==2&&value.ToUpperInvariant()=="ENTITIES")inEntities=true;
            else if(inEntities&&code==0&&value.ToUpperInvariant()=="ENDSEC"){entityEnd=i;break;}
            else if(inEntities&&(code==10||code==11||code==13||code==14)&&double.TryParse(value,NumberStyles.Float,Invariant,out double x)){if(!hasX){minX=maxX=x;hasX=true;}else{minX=Math.Min(minX,x);maxX=Math.Max(maxX,x);}}
            else if(inEntities&&(code==20||code==21||code==23||code==24)&&double.TryParse(value,NumberStyles.Float,Invariant,out double y)){if(!hasY){minY=maxY=y;hasY=true;}else{minY=Math.Min(minY,y);maxY=Math.Max(maxY,y);}}
        }
        if(entityEnd<0)throw new InvalidDataException("TEXT - Không tìm thấy ranh giới ENTITIES/ENDSEC.");
        double cx=(minX+maxX)/2,h=Math.Abs(textHeight);if(h<0.1)h=10;double gap=Math.Abs(textLineGap);if(gap<h*1.2)gap=h*1.2;double baseY=minY+textYOffset;
        int before=CountDxfEntities(lines);
        if(!EnsureInfoLayerAndStyle(lines))throw new InvalidDataException("TEXT - Không tìm thấy TABLES/LAYER/STYLE phù hợp để tạo layer/style thử nghiệm.");
        if(!RefreshMetrics(lines,out entityEnd,out minX,out maxX,out minY,out maxY))throw new InvalidDataException("TEXT - Không quét lại được ENTITIES sau khi cập nhật TABLES.");
        string[] info={"DO DAY: "+item.Thickness.Replace("T",""),"SO LUONG: "+item.Quantity.ToString(),"VAT LIEU: "+CleanTextForDxf(item.Material),"PART NUMBER: "+CleanTextForDxf(item.PartNumber ?? item.DetailName)};
        double startY=baseY+(info.Length-1)*gap;var insert=new List<string>();
        foreach(int n in Enumerable.Range(0,info.Length))
        {
            string text=info[n];double width=h*0.6*text.Length;double x;
            if(textAlignment=="Căn giữa"&&width<=maxX-minX){x=cx-width/2;if(x<minX)x=minX;if(x+width>maxX)x=maxX-width;}else x=minX;
            double y=startY-n*gap;
            insert.AddRange(new[]{"0","TEXT","8","DXF_INFO","10",x.ToString("0.###",Invariant),"20",y.ToString("0.###",Invariant),"30","0","40",h.ToString("0.###",Invariant),"1",text,"7","DXF_INFO_STYLE"});
        }
        lines.InsertRange(entityEnd,insert);int after=CountDxfEntities(lines);
        if(after!=before+info.Length)throw new InvalidDataException($"TEXT - Số entity thay đổi bất thường trước/sau khi chèn: {before} -> {after}");
        if(!ValidateDxfLines(lines))throw new InvalidDataException("TEXT - DXF không hợp lệ sau khi chèn.");
    }

    public static bool EnsureInfoLayerAndStyle(List<string> lines)
    {
        int layerTable=-1,styleTable=-1;
        for(int i=0;i<lines.Count-3;i+=2)if(lines[i].Trim()=="0"&&lines[i+1].Trim().ToUpperInvariant()=="TABLE") {if(lines[i+3].Trim().ToUpperInvariant()=="LAYER")layerTable=i;if(lines[i+3].Trim().ToUpperInvariant()=="STYLE")styleTable=i;}
        if(layerTable<0||styleTable<0)return false;
        int layerEnd=FindEndTab(lines,layerTable),styleEnd=FindEndTab(lines,styleTable);if(layerEnd<0||styleEnd<0)return false;
        bool hasLayer=HasTableName(lines,layerTable,layerEnd,"DXF_INFO"),hasStyle=HasTableName(lines,styleTable,styleEnd,"DXF_INFO_STYLE");
        if(!hasStyle){lines.InsertRange(styleEnd,new[]{"0","STYLE","2","DXF_INFO_STYLE","70","0","40","0","41","1","50","0","71","0","42","10","3","txt.shx","4",""});}
        if(!hasLayer)
        {
            lines.InsertRange(layerEnd,new[]{"0","LAYER","2","DXF_INFO","70","0","62","7","6","CONTINUOUS"});
            if (TryFindLayerTable(lines, out var updatedLayerTable, out _, out var recordsStart, out var recordsEnd))
                UpdateLayerTableCount(lines, updatedLayerTable, recordsStart, CountLayerRecords(lines, recordsStart, recordsEnd));
        }
        return true;
    }
    private static int CountLayerRecords(List<string> lines, int start, int end)
    {
        var count = 0;
        for (var index = start; index < end - 1; index += 2)
            if (lines[index].Trim() == "0" && lines[index + 1].Trim().Equals("LAYER", StringComparison.OrdinalIgnoreCase))
                count++;
        return count;
    }
    private static int FindEndTab(List<string> a,int start){for(int i=start;i<a.Count-1;i+=2)if(a[i].Trim()=="0"&&a[i+1].Trim().ToUpperInvariant()=="ENDTAB")return i;return -1;}
    private static bool HasTableName(List<string>a,int start,int end,string name){for(int i=start;i<end;i+=2)if(a[i].Trim()=="2"&&i+1<a.Count&&a[i+1].Trim().ToUpperInvariant()==name)return true;return false;}
    private static bool RefreshMetrics(List<string>a,out int end,out double minX,out double maxX,out double minY,out double maxY)
    {
        end=-1;minX=maxX=minY=maxY=0;bool xFound=false,yFound=false,inEnt=false;
        for(int i=0;i<a.Count-1;i+=2){string c=a[i].Trim(),v=a[i+1].Trim();if(!int.TryParse(c,out int code))continue;if(code==2&&v.ToUpperInvariant()=="ENTITIES")inEnt=true;else if(inEnt&&code==0&&v.ToUpperInvariant()=="ENDSEC"){end=i;break;}else if(inEnt&&code==10&&double.TryParse(v,NumberStyles.Float,Invariant,out double x)){if(!xFound){minX=maxX=x;xFound=true;}else{minX=Math.Min(minX,x);maxX=Math.Max(maxX,x);}}else if(inEnt&&code==20&&double.TryParse(v,NumberStyles.Float,Invariant,out double y)){if(!yFound){minY=maxY=y;yFound=true;}else{minY=Math.Min(minY,y);maxY=Math.Max(maxY,y);}}}
        return end>=0;
    }
    public static int CountDxfEntities(IList<string> lines){bool inEntities=false;int count=0;for(int i=0;i<lines.Count-1;i+=2){string c=lines[i].Trim(),v=lines[i+1].Trim().ToUpperInvariant();if(c=="2"&&v=="ENTITIES")inEntities=true;else if(inEntities&&c=="0"&&v=="ENDSEC")break;else if(inEntities&&c=="0")count++;}return count;}
    public IReadOnlyList<string> Merge(
        IReadOnlyList<string> inputPaths,
        string outputPath,
        double spacing,
        string orientation,
        int sheetsPerRow,
        IReadOnlyList<string>? groupKeys = null,
        IReadOnlyList<string>? rowLabels = null,
        IReadOnlyDictionary<string, string>? layerColors = null,
        IReadOnlyList<string>? centerLabels = null,
        IReadOnlyList<string>? partNumberLabels = null)
    {
        ArgumentNullException.ThrowIfNull(inputPaths);
        ArgumentException.ThrowIfNullOrWhiteSpace(outputPath);
        if (inputPaths.Count == 0)
            throw new ArgumentException("Không có DXF để gộp.", nameof(inputPaths));
        if (spacing < 0)
            throw new ArgumentOutOfRangeException(nameof(spacing));
        if (sheetsPerRow < 1)
            throw new ArgumentOutOfRangeException(nameof(sheetsPerRow));
        if (groupKeys is not null && groupKeys.Count != inputPaths.Count)
            throw new ArgumentException("Số khóa nhóm phải bằng số file DXF đầu vào.", nameof(groupKeys));
        if (rowLabels is not null && rowLabels.Count != inputPaths.Count)
            throw new ArgumentException("Số nhãn hàng phải bằng số file DXF đầu vào.", nameof(rowLabels));
        if (centerLabels is not null && centerLabels.Count != inputPaths.Count)
            throw new ArgumentException("Số nhãn tâm phải bằng số file DXF đầu vào.", nameof(centerLabels));
        if (partNumberLabels is not null && partNumberLabels.Count != inputPaths.Count)
            throw new ArgumentException("Số nhãn Part Number phải bằng số file DXF đầu vào.", nameof(partNumberLabels));

        var bounds = new List<(double MinX, double MinY, double MaxX, double MaxY)>();
        var entitySections = new List<List<string>>();
        var layerRecordsByName = new Dictionary<string, DxfLayerRecord>(StringComparer.OrdinalIgnoreCase);
        var warnings = new List<string>();
        foreach (var inputPath in inputPaths)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(inputPath);
            if (!File.Exists(inputPath))
                throw new FileNotFoundException("Không tìm thấy DXF đầu vào.", inputPath);
            var lines = File.ReadAllLines(inputPath, DxfEncoding()).ToList();
            if (!ValidateDxfLines(lines))
                throw new InvalidDataException("DXF đầu vào không hợp lệ: " + inputPath);
            if (!TryGetEntities(lines, out var entities))
                throw new InvalidDataException("Không tìm thấy ENTITIES trong DXF: " + inputPath);
            bounds.Add(GetBounds(entities));
            entitySections.Add(entities);
            foreach (var layerRecord in GetLayerRecords(lines, inputPath))
            {
                if (layerRecordsByName.TryGetValue(layerRecord.Name, out var existing))
                {
                    if (!LayerRecordsMatch(existing.Lines, layerRecord.Lines))
                        warnings.Add($"Layer '{layerRecord.Name}' có cấu hình khác nhau trong '{existing.SourcePath}' và '{inputPath}'; giữ cấu hình từ file xuất trước.");
                    continue;
                }
                layerRecordsByName.Add(layerRecord.Name, layerRecord);
            }
        }

        var rowLabelWidth = orientation == "Kết hợp ngang + dọc" && rowLabels is not null
            ? RowLabelGutterWidth
            : 0;
        var offsets = CalculateOffsets(bounds, spacing, orientation, sheetsPerRow, groupKeys, rowLabelWidth);
        var baseLines = File.ReadAllLines(inputPaths[0], DxfEncoding()).ToList();
        MergeLayerRecords(baseLines, layerRecordsByName.Values);
        if (!TryFindEntitiesRange(baseLines, out var start, out var end))
            throw new InvalidDataException("Không tìm thấy ENTITIES trong DXF gốc.");

        var combinedEntities = new List<string>();
        for (var index = 0; index < entitySections.Count; index++)
        {
            var boundsItem = bounds[index];
            var offsetX = offsets[index].X - boundsItem.MinX;
            var offsetY = offsets[index].Y - boundsItem.MinY;
            AddTranslatedEntities(combinedEntities, entitySections[index], offsetX, offsetY);
        }
        baseLines.RemoveRange(start, end - start);
        baseLines.InsertRange(start, combinedEntities);
        if (rowLabelWidth > 0)
            AddRowLabels(baseLines, bounds, offsets, rowLabels!);
        if (centerLabels is not null)
            AddCenterLabels(baseLines, bounds, offsets, centerLabels);
        if (partNumberLabels is not null)
            AddPartNumberLabels(baseLines, bounds, offsets, partNumberLabels);
        ApplyLayerColors(baseLines, layerColors);
        if (!ValidateDxfLines(baseLines))
            throw new InvalidDataException("DXF gộp không hợp lệ sau khi ghép.");
        WriteAtomically(outputPath, baseLines);
        return warnings.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    }

    public static void ApplyLayerColors(List<string> lines, IReadOnlyDictionary<string, string>? layerColors)
    {
        ArgumentNullException.ThrowIfNull(lines);
        if (layerColors is null || layerColors.Count == 0)
            return;

        var parsedColors = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var (layerName, colorValue) in layerColors)
        {
            if (string.IsNullOrWhiteSpace(layerName)
                || !int.TryParse(colorValue, NumberStyles.None, Invariant, out var colorIndex)
                || colorIndex is < 1 or > 255)
                throw new InvalidDataException($"Màu ACI của layer '{layerName}' phải là số nguyên từ 1 đến 255.");
            parsedColors[layerName] = colorIndex;
        }

        if (!TryFindLayerTable(lines, out _, out _, out var recordsStart, out var recordsEnd))
            return;

        var records = new List<(int Start, int End, string Name)>();
        for (var index = recordsStart; index < recordsEnd;)
        {
            if (lines[index].Trim() != "0"
                || !lines[index + 1].Trim().Equals("LAYER", StringComparison.OrdinalIgnoreCase))
            {
                index += 2;
                continue;
            }

            var recordEnd = index + 2;
            while (recordEnd < recordsEnd && lines[recordEnd].Trim() != "0")
                recordEnd += 2;
            var name = GetLayerRecordName(lines.GetRange(index, recordEnd - index));
            if (!string.IsNullOrWhiteSpace(name))
                records.Add((index, recordEnd, name));
            index = recordEnd;
        }

        foreach (var record in records.AsEnumerable().Reverse())
        {
            if (!parsedColors.TryGetValue(record.Name, out var colorIndex))
                continue;

            var colorCodeIndex = -1;
            var insertIndex = record.End;
            var oldColor = 0;
            for (var index = record.Start + 2; index < record.End; index += 2)
            {
                if (lines[index].Trim() == "62")
                {
                    colorCodeIndex = index;
                    int.TryParse(lines[index + 1].Trim(), NumberStyles.Integer, Invariant, out oldColor);
                    break;
                }
                if (lines[index].Trim() == "6")
                    insertIndex = index;
            }

            var signedColorIndex = oldColor < 0 ? -colorIndex : colorIndex;
            if (colorCodeIndex >= 0)
                lines[colorCodeIndex + 1] = signedColorIndex.ToString(Invariant);
            else
                lines.InsertRange(insertIndex, new[] { "62", signedColorIndex.ToString(Invariant) });
        }
    }

    private static double GetRowLabelGutterWidth(IReadOnlyList<string> rowLabels)
    {
        var longestLineLength = 0;
        foreach (var label in rowLabels)
        {
            var lines = label.Split('\n');
            if (lines.Length != 2 || lines.Any(string.IsNullOrWhiteSpace))
                throw new ArgumentException("Mỗi nhãn hàng phải có hai dòng nội dung.", nameof(rowLabels));
            longestLineLength = Math.Max(longestLineLength, lines.Max(line => line.Length));
        }
        return longestLineLength == 0 ? 0 : longestLineLength * 6 + 30;
    }

    private static void AddRowLabels(
        List<string> lines,
        IReadOnlyList<(double MinX, double MinY, double MaxX, double MaxY)> bounds,
        IReadOnlyList<(double X, double Y)> offsets,
        IReadOnlyList<string> rowLabels)
    {
        EnsureLayerRecord(lines, "DXF_INFO", 7);
        if (!TryFindEntitiesRange(lines, out var _, out var entitiesEnd))
            throw new InvalidDataException("Không tìm thấy ENTITIES để chèn nhãn vật tư.");

        var labels = new List<string>();
        for (var index = 0; index < offsets.Count;)
        {
            var rowY = offsets[index].Y;
            var rowHeight = 0.0;
            var rowEnd = index;
            while (rowEnd < offsets.Count && offsets[rowEnd].Y == rowY)
            {
                rowHeight = Math.Max(rowHeight, bounds[rowEnd].MaxY - bounds[rowEnd].MinY);
                rowEnd++;
            }

            var labelLines = rowLabels[index].Split('\n');
            var centerY = rowY + rowHeight / 2;
            AddTextEntity(labels, labelLines[0], 0, centerY + RowLabelLineGap / 2, RowLabelTextHeight);
            AddTextEntity(labels, labelLines[1], 0, centerY - RowLabelLineGap / 2, RowLabelTextHeight);
            index = rowEnd;
        }

        lines.InsertRange(entitiesEnd, labels);
    }

    private static void AddCenterLabels(
        List<string> lines,
        IReadOnlyList<(double MinX, double MinY, double MaxX, double MaxY)> bounds,
        IReadOnlyList<(double X, double Y)> offsets,
        IReadOnlyList<string> centerLabels)
    {
        EnsureLayerRecord(lines, "DXF_INFO", 7);
        if (!TryFindEntitiesRange(lines, out var _, out var entitiesEnd))
            throw new InvalidDataException("Không tìm thấy ENTITIES để chèn nhãn tâm part.");

        var labels = new List<string>();
        for (var index = 0; index < offsets.Count; index++)
        {
            var width = bounds[index].MaxX - bounds[index].MinX;
            var height = bounds[index].MaxY - bounds[index].MinY;
            var centerX = offsets[index].X + width / 2;
            var centerY = offsets[index].Y + height / 2;
            var text = centerLabels[index];
            var textHeight = CalculateCenterTextHeight(width, height, text);
            var textWidth = textHeight * 0.6 * text.Length;
            AddTextEntity(labels, text, centerX - textWidth / 2, centerY, textHeight);
        }
        lines.InsertRange(entitiesEnd, labels);
    }

    private static void AddPartNumberLabels(
        List<string> lines,
        IReadOnlyList<(double MinX, double MinY, double MaxX, double MaxY)> bounds,
        IReadOnlyList<(double X, double Y)> offsets,
        IReadOnlyList<string> partNumberLabels)
    {
        EnsureLayerRecord(lines, "DXF_INFO", 7);
        if (!TryFindEntitiesRange(lines, out var _, out var entitiesEnd))
            throw new InvalidDataException("Không tìm thấy ENTITIES để chèn Part Number dưới chi tiết.");

        var labels = new List<string>();
        for (var index = 0; index < offsets.Count; index++)
        {
            var width = bounds[index].MaxX - bounds[index].MinX;
            var height = bounds[index].MaxY - bounds[index].MinY;
            var text = partNumberLabels[index];
            var textHeight = CalculateCenterTextHeight(width, height, text);
            var textWidth = textHeight * 0.6 * text.Length;
            var centerX = offsets[index].X + width / 2;
            var baselineY = offsets[index].Y - PartNumberLabelGap - textHeight;
            AddTextEntity(labels, text, centerX - textWidth / 2, baselineY, textHeight);
        }
        lines.InsertRange(entitiesEnd, labels);
    }

    public static double CalculateCenterTextHeight(double sheetWidth, double sheetHeight, string text)
    {
        if (!double.IsFinite(sheetWidth) || sheetWidth <= 0
            || !double.IsFinite(sheetHeight) || sheetHeight <= 0)
            throw new ArgumentOutOfRangeException(nameof(sheetWidth), "Kích thước sheet không hợp lệ.");
        ArgumentException.ThrowIfNullOrWhiteSpace(text);
        var availableHeight = sheetHeight * 0.20;
        var availableWidth = sheetWidth * 0.70;
        var fittedHeight = availableWidth / (0.6 * text.Length);
        var height = Math.Min(CenterLabelMaxHeight, Math.Min(availableHeight, fittedHeight));
        return Math.Clamp(height, 1.0, CenterLabelMaxHeight);
    }

    private static void AddTextEntity(List<string> destination, string text, double x, double y, double height)
    {
        destination.AddRange(new[]
        {
            "0", "TEXT", "8", "DXF_INFO", "10", x.ToString("0.####", Invariant), "20", y.ToString("0.####", Invariant),
            "30", "0", "40", height.ToString("0.####", Invariant), "1", text
        });
    }

    private static void EnsureLayerRecord(List<string> lines, string layerName, int colorIndex)
    {
        var layerRecord = new[] { "0", "LAYER", "2", layerName, "70", "0", "62", colorIndex.ToString(Invariant), "6", "CONTINUOUS" };
        if (TryFindLayerTable(lines, out var tableStart, out var tableEnd, out var recordsStart, out var recordsEnd))
        {
            if (GetLayerRecords(lines, string.Empty).Any(record => record.Name.Equals(layerName, StringComparison.OrdinalIgnoreCase)))
                return;
            lines.InsertRange(tableEnd, layerRecord);
            UpdateLayerTableCount(lines, tableStart, recordsStart, CountLayerRecords(lines, recordsStart, recordsEnd + layerRecord.Length));
            return;
        }

        var tableLines = new List<string> { "0", "TABLE", "2", "LAYER", "70", "1" };
        tableLines.AddRange(layerRecord);
        tableLines.AddRange(new[] { "0", "ENDTAB" });
        if (TryFindSectionRange(lines, "TABLES", out _, out var tablesEnd))
        {
            lines.InsertRange(tablesEnd, tableLines);
            return;
        }
        if (!TryFindSectionHeader(lines, "ENTITIES", out var entitiesSectionStart))
            throw new InvalidDataException("Không tìm thấy ENTITIES để tạo bảng layer nhãn vật tư.");
        var tablesSection = new List<string> { "0", "SECTION", "2", "TABLES" };
        tablesSection.AddRange(tableLines);
        tablesSection.AddRange(new[] { "0", "ENDSEC" });
        lines.InsertRange(entitiesSectionStart, tablesSection);
    }

    public static IReadOnlyList<(double X, double Y)> CalculateOffsets(
        IReadOnlyList<(double MinX, double MinY, double MaxX, double MaxY)> bounds,
        double spacing,
        string orientation,
        int sheetsPerRow,
        IReadOnlyList<string>? groupKeys = null,
        double rowLabelWidth = 0)
    {
        ArgumentNullException.ThrowIfNull(bounds);
        if (groupKeys is not null && groupKeys.Count != bounds.Count)
            throw new ArgumentException("Số khóa nhóm phải bằng số DXF.", nameof(groupKeys));
        if (!double.IsFinite(rowLabelWidth) || rowLabelWidth < 0)
            throw new ArgumentOutOfRangeException(nameof(rowLabelWidth));
        var offsets = new List<(double X, double Y)>(bounds.Count);
        if (bounds.Count == 0)
            return offsets;

        if (orientation == "Hàng dọc (dưới \u2192 trên)")
        {
            var y = 0.0;
            for (var index = 0; index < bounds.Count; index++)
            {
                offsets.Add((0, y));
                y += bounds[index].MaxY - bounds[index].MinY + spacing;
            }
            return offsets;
        }

        var combined = orientation == "Kết hợp ngang + dọc";
        if (!combined)
        {
            var x = 0.0;
            for (var index = 0; index < bounds.Count; index++)
            {
                offsets.Add((x, 0));
                x += bounds[index].MaxX - bounds[index].MinX + spacing;
            }
            return offsets;
        }

        if (sheetsPerRow < 1)
            throw new ArgumentOutOfRangeException(nameof(sheetsPerRow));
        var rowX = rowLabelWidth;
        var rowY = 0.0;
        var rowHeight = 0.0;
        var rowSheetCount = 0;
        for (var index = 0; index < bounds.Count; index++)
        {
            var groupChanged = index > 0
                && groupKeys is not null
                && !string.Equals(groupKeys[index], groupKeys[index - 1], StringComparison.OrdinalIgnoreCase);
            if (index > 0 && (groupChanged || rowSheetCount >= sheetsPerRow))
            {
                rowX = rowLabelWidth;
                rowY += rowHeight + spacing;
                rowHeight = 0;
                rowSheetCount = 0;
            }
            var width = bounds[index].MaxX - bounds[index].MinX;
            var height = bounds[index].MaxY - bounds[index].MinY;
            offsets.Add((rowX, rowY));
            rowX += width + spacing;
            rowHeight = Math.Max(rowHeight, height);
            rowSheetCount++;
        }
        return offsets;
    }

    private static bool TryGetEntities(List<string> lines, out List<string> entities)
    {
        entities = new List<string>();
        if (!TryFindEntitiesRange(lines, out var start, out var end))
            return false;
        for (var index = start; index < end; index++)
            entities.Add(lines[index]);
        return true;
    }

    private static IReadOnlyList<DxfLayerRecord> GetLayerRecords(List<string> lines, string sourcePath)
    {
        var records = new List<DxfLayerRecord>();
        if (!TryFindLayerTable(lines, out _, out _, out var recordsStart, out var recordsEnd))
            return records;

        for (var index = recordsStart; index < recordsEnd;)
        {
            if (lines[index].Trim() != "0"
                || !lines[index + 1].Trim().Equals("LAYER", StringComparison.OrdinalIgnoreCase))
            {
                index += 2;
                continue;
            }

            var recordEnd = index + 2;
            while (recordEnd < recordsEnd && lines[recordEnd].Trim() != "0")
                recordEnd += 2;
            var recordLines = lines.GetRange(index, recordEnd - index);
            var name = GetLayerRecordName(recordLines);
            if (!string.IsNullOrWhiteSpace(name))
                records.Add(new DxfLayerRecord(name, recordLines, sourcePath));
            index = recordEnd;
        }
        return records;
    }

    private static string? GetLayerRecordName(IReadOnlyList<string> recordLines)
    {
        for (var index = 2; index < recordLines.Count - 1; index += 2)
        {
            if (recordLines[index].Trim() == "2")
                return recordLines[index + 1].Trim();
        }
        return null;
    }

    private static bool LayerRecordsMatch(IReadOnlyList<string> first, IReadOnlyList<string> second)
    {
        if (first.Count != second.Count)
            return false;
        for (var index = 0; index < first.Count; index += 2)
        {
            if (!string.Equals(first[index].Trim(), second[index].Trim(), StringComparison.OrdinalIgnoreCase)
                || !string.Equals(first[index + 1].Trim(), second[index + 1].Trim(), StringComparison.OrdinalIgnoreCase))
                return false;
        }
        return true;
    }

    private static void MergeLayerRecords(List<string> destination, IEnumerable<DxfLayerRecord> layerRecords)
    {
        var records = layerRecords.ToArray();
        if (records.Length == 0)
            return;

        if (TryFindLayerTable(destination, out var tableStart, out _, out var recordsStart, out var recordsEnd))
        {
            destination.RemoveRange(recordsStart, recordsEnd - recordsStart);
            var updatedRecordsEnd = recordsStart;
            foreach (var record in records)
            {
                destination.InsertRange(updatedRecordsEnd, record.Lines);
                updatedRecordsEnd += record.Lines.Count;
            }
            UpdateLayerTableCount(destination, tableStart, recordsStart, records.Length);
            return;
        }

        var tableLines = new List<string> { "0", "TABLE", "2", "LAYER", "70", records.Length.ToString(Invariant) };
        foreach (var record in records)
            tableLines.AddRange(record.Lines);
        tableLines.AddRange(new[] { "0", "ENDTAB" });

        if (TryFindSectionRange(destination, "TABLES", out _, out var tablesEnd))
        {
            destination.InsertRange(tablesEnd, tableLines);
            return;
        }

        if (!TryFindSectionHeader(destination, "ENTITIES", out var entitiesSectionStart))
            throw new InvalidDataException("Không tìm thấy section ENTITIES để bổ sung bảng LAYER.");
        var tablesSection = new List<string> { "0", "SECTION", "2", "TABLES" };
        tablesSection.AddRange(tableLines);
        tablesSection.AddRange(new[] { "0", "ENDSEC" });
        destination.InsertRange(entitiesSectionStart, tablesSection);
    }

    private static void UpdateLayerTableCount(List<string> lines, int tableStart, int recordsStart, int count)
    {
        for (var index = tableStart + 2; index < recordsStart; index += 2)
        {
            if (lines[index].Trim() == "70")
            {
                lines[index + 1] = count.ToString(Invariant);
                return;
            }
        }
        lines.InsertRange(tableStart + 4, new[] { "70", count.ToString(Invariant) });
    }

    private static bool TryFindLayerTable(
        List<string> lines,
        out int tableStart,
        out int tableEnd,
        out int recordsStart,
        out int recordsEnd)
    {
        tableStart = tableEnd = recordsStart = recordsEnd = -1;
        if (!TryFindSectionRange(lines, "TABLES", out var tablesStart, out var tablesEnd))
            return false;

        for (var index = tablesStart; index < tablesEnd - 3; index += 2)
        {
            if (lines[index].Trim() != "0"
                || !lines[index + 1].Trim().Equals("TABLE", StringComparison.OrdinalIgnoreCase)
                || lines[index + 2].Trim() != "2"
                || !lines[index + 3].Trim().Equals("LAYER", StringComparison.OrdinalIgnoreCase))
                continue;

            tableStart = index;
            for (var end = index + 2; end < tablesEnd - 1; end += 2)
            {
                if (lines[end].Trim() == "0"
                    && lines[end + 1].Trim().Equals("ENDTAB", StringComparison.OrdinalIgnoreCase))
                {
                    tableEnd = end;
                    break;
                }
            }
            if (tableEnd < 0)
                return false;

            recordsStart = tableStart + 4;
            while (recordsStart < tableEnd
                && !(lines[recordsStart].Trim() == "0"
                    && lines[recordsStart + 1].Trim().Equals("LAYER", StringComparison.OrdinalIgnoreCase)))
                recordsStart += 2;
            recordsEnd = tableEnd;
            return true;
        }
        return false;
    }

    private static bool TryFindSectionRange(List<string> lines, string sectionName, out int sectionStart, out int sectionEnd)
    {
        sectionStart = sectionEnd = -1;
        if (!TryFindSectionHeader(lines, sectionName, out var headerStart))
            return false;

        sectionStart = headerStart + 4;
        for (var index = sectionStart; index < lines.Count - 1; index += 2)
        {
            if (lines[index].Trim() == "0"
                && lines[index + 1].Trim().Equals("ENDSEC", StringComparison.OrdinalIgnoreCase))
            {
                sectionEnd = index;
                return true;
            }
        }
        return false;
    }

    private static bool TryFindSectionHeader(List<string> lines, string sectionName, out int sectionStart)
    {
        sectionStart = -1;
        for (var index = 0; index < lines.Count - 3; index += 2)
        {
            if (lines[index].Trim() == "0"
                && lines[index + 1].Trim().Equals("SECTION", StringComparison.OrdinalIgnoreCase)
                && lines[index + 2].Trim() == "2"
                && lines[index + 3].Trim().Equals(sectionName, StringComparison.OrdinalIgnoreCase))
            {
                sectionStart = index;
                return true;
            }
        }
        return false;
    }

    private static bool TryFindEntitiesRange(List<string> lines, out int start, out int end)
    {
        start = -1;
        end = -1;
        for (var i = 0; i < lines.Count - 3; i += 2)
        {
            if (lines[i].Trim() == "0" && lines[i + 1].Trim().Equals("SECTION", StringComparison.OrdinalIgnoreCase)
                && lines[i + 2].Trim() == "2" && lines[i + 3].Trim().Equals("ENTITIES", StringComparison.OrdinalIgnoreCase))
            {
                start = i + 4;
                for (var j = start; j < lines.Count - 1; j += 2)
                {
                    if (lines[j].Trim() == "0" && lines[j + 1].Trim().Equals("ENDSEC", StringComparison.OrdinalIgnoreCase))
                    {
                        end = j;
                        return true;
                    }
                }
            }
        }
        return false;
    }

    private static (double MinX, double MinY, double MaxX, double MaxY) GetBounds(List<string> entities)
    {
        double minX = 0, minY = 0, maxX = 0, maxY = 0;
        var hasX = false;
        var hasY = false;
        for (var i = 0; i < entities.Count - 1; i += 2)
        {
            if (!int.TryParse(entities[i].Trim(), out var code)
                || !double.TryParse(entities[i + 1].Trim(), NumberStyles.Float, Invariant, out var value))
                continue;
            if (code >= 10 && code <= 18)
            {
                if (!hasX) { minX = maxX = value; hasX = true; }
                else { minX = Math.Min(minX, value); maxX = Math.Max(maxX, value); }
            }
            if (code >= 20 && code <= 28)
            {
                if (!hasY) { minY = maxY = value; hasY = true; }
                else { minY = Math.Min(minY, value); maxY = Math.Max(maxY, value); }
            }
        }
        if (!hasX) { minX = maxX = 0; }
        if (!hasY) { minY = maxY = 0; }
        return (minX, minY, maxX, maxY);
    }

    private static void AddTranslatedEntities(List<string> destination, List<string> entities, double offsetX, double offsetY)
    {
        for (var i = 0; i < entities.Count - 1; i += 2)
        {
            var codeText = entities[i].Trim();
            var value = entities[i + 1];
            if (int.TryParse(codeText, out var code)
                && double.TryParse(value.Trim(), NumberStyles.Float, Invariant, out var number))
            {
                if (code >= 10 && code <= 18)
                    value = (number + offsetX).ToString("0.####", Invariant);
                else if (code >= 20 && code <= 28)
                    value = (number + offsetY).ToString("0.####", Invariant);
            }
            destination.Add(codeText);
            destination.Add(value);
        }
    }
    public static string CleanTextForDxf(string? value)
    {
        if(string.IsNullOrEmpty(value))return "";string t=value.Replace("\r"," ").Replace("\n"," ").Replace('|',' ').Replace('đ','d').Replace('Đ','D');
        string decomposed=t.Normalize(NormalizationForm.FormD);var sb=new StringBuilder();foreach(char ch in decomposed)if(CharUnicodeInfo.GetUnicodeCategory(ch)!=UnicodeCategory.NonSpacingMark)sb.Append(ch);
        string output=sb.ToString().Normalize(NormalizationForm.FormC);var ascii=new StringBuilder();foreach(char ch in output)ascii.Append(ch>=32&&ch<=126?ch:'?');return ascii.ToString();
    }
    private static void WriteAtomically(string path,List<string> lines){string full=Path.GetFullPath(path),dir=Path.GetDirectoryName(full)!;Directory.CreateDirectory(dir);string temp=Path.Combine(dir,Path.GetFileName(full)+".tmp_"+Guid.NewGuid().ToString("N"));try{File.WriteAllLines(temp,lines,DxfEncoding());File.Move(temp,full,true);}finally{if(File.Exists(temp))File.Delete(temp);}}
    private sealed class EntityRange{public int Start;public int End;public string Type="";public bool Removed;}
    private sealed class BendGroup{public string Layer="";public double Ux,Uy,D,TMin,TMax;public List<string> Template{get;}=new();}
    private sealed record DxfLayerRecord(string Name, List<string> Lines, string SourcePath);
}

public sealed record DxfProcessOptions(string DxfOptions, string BendMode, double BendUpLen, double BendUpInset,
    double BendDownLen, double BendDownInset, bool AddInfoText, string TextAlignment, double TextHeight,
    double TextLineGap, double TextYOffset, IReadOnlyCollection<string>? ExcludedLayers = null,
    IReadOnlyDictionary<string, string>? LayerColors = null);

public sealed record DxfProcessResult(int BendLinesProcessed, int TextEntitiesAdded, bool Valid);
