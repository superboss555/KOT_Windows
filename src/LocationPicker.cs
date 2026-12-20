using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;

namespace KOT {
  public enum LocationSource { Coordinates, TimeZone, City }
  public sealed class LocationInput {
    public LocationSource Source {get;set;}
    public LocationSource? Authority {get;set;}
    public string TimeZoneId {get;set;}
    public string CityId {get;set;}
    public double? ManualLatitude {get;set;}
    public double? ManualLongitude {get;set;}
  }
  internal sealed class SolarPlace {
    internal readonly string Id,Name,Reference;
    internal readonly double Latitude,Longitude;
    internal SolarPlace(string id,string name,double lat,double lon,string reference=null){
      Id=id;Name=name;Latitude=lat;Longitude=lon;Reference=reference;
    }
    public override string ToString(){return Name;}
  }
  internal static class LocationCatalog {
    internal static readonly SolarPlace[] Cities={
      new SolarPlace("moscow","Москва",55.7558,37.6173),
      new SolarPlace("petersburg","Санкт-Петербург",59.9386,30.3141),
      new SolarPlace("novosibirsk","Новосибирск",55.0302,82.9204),
      new SolarPlace("ekaterinburg","Екатеринбург",56.8389,60.6057),
      new SolarPlace("kazan","Казань",55.7961,49.1064),
      new SolarPlace("nizhny","Нижний Новгород",56.3269,44.0059),
      new SolarPlace("krasnoyarsk","Красноярск",56.0153,92.8932),
      new SolarPlace("chelyabinsk","Челябинск",55.1644,61.4368),
      new SolarPlace("samara","Самара",53.1959,50.1002),
      new SolarPlace("ufa","Уфа",54.7388,55.9721),
      new SolarPlace("rostov","Ростов-на-Дону",47.2357,39.7015),
      new SolarPlace("omsk","Омск",54.9885,73.3242),
      new SolarPlace("krasnodar","Краснодар",45.0355,38.9753),
      new SolarPlace("perm","Пермь",58.0105,56.2502),
      new SolarPlace("voronezh","Воронеж",51.6608,39.2003),
      new SolarPlace("volgograd","Волгоград",48.7080,44.5133),
      new SolarPlace("kaliningrad","Калининград",54.7104,20.4522),
      new SolarPlace("irkutsk","Иркутск",52.2864,104.2807),
      new SolarPlace("vladivostok","Владивосток",43.1155,131.8855),
      new SolarPlace("sochi","Сочи",43.5855,39.7231),
      new SolarPlace("yakutsk","Якутск",62.0355,129.6755)
    };
    internal static readonly SolarPlace[] Zones=ReadZones();
    internal static SolarPlace ZoneForCity(SolarPlace city){
      string id;
      switch(city.Id){
        case "samara":id="Russia Time Zone 3";break;
        case "kaliningrad":id="Kaliningrad Standard Time";break;
        case "ekaterinburg":case "chelyabinsk":case "ufa":case "perm":id="Ekaterinburg Standard Time";break;
        case "omsk":id="Omsk Standard Time";break;
        case "novosibirsk":id="N. Central Asia Standard Time";break;
        case "krasnoyarsk":id="North Asia Standard Time";break;
        case "irkutsk":id="North Asia East Standard Time";break;
        case "yakutsk":id="Yakutsk Standard Time";break;
        case "vladivostok":id="Vladivostok Standard Time";break;
        case "volgograd":id="Volgograd Standard Time";break;
        default:id="Russian Standard Time";break;
      }
      return Array.Find(Zones,z=>z.Id==id);
    }
    internal static double Distance(double lat,double lon,SolarPlace other){
      const double rad=Math.PI/180;
      double dLat=(other.Latitude-lat)*rad,dLon=(other.Longitude-lon)*rad;
      double s=Math.Sin(dLat/2),t=Math.Sin(dLon/2);
      double a=s*s+Math.Cos(lat*rad)*Math.Cos(other.Latitude*rad)*t*t;
      return 12742*Math.Asin(Math.Sqrt(Math.Min(1,Math.Max(0,a))));
    }
    internal static SolarPlace Closest(SolarPlace[] choices,double lat,double lon,double maximum,Predicate<SolarPlace> allowed=null){
      SolarPlace best=null;
      foreach(var choice in choices){
        if(allowed!=null&&!allowed(choice))continue;
        double distance=Distance(lat,lon,choice);
        if(distance<maximum){best=choice;maximum=distance;}
      }
      return best;
    }
    static SolarPlace[] ReadZones(){
      var reference=new Dictionary<string,string[]>(StringComparer.OrdinalIgnoreCase);
      foreach(string row in ZoneReferenceData.Rows.Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries)){
        var parts=row.Split('|');reference[parts[0]]=parts;
      }
      var result=new List<SolarPlace>();
      foreach(var zone in TimeZoneInfo.GetSystemTimeZones()){
        string[] p;
        if(!reference.TryGetValue(zone.Id,out p))continue;
        double lat=Double.Parse(p[1],CultureInfo.InvariantCulture),lon=Double.Parse(p[2],CultureInfo.InvariantCulture);
        string point=p[3].Length==0?"экватор, долгота "+lon.ToString("0.##",CultureInfo.CurrentCulture)+"°":LocalName(p[3]);
        result.Add(new SolarPlace(zone.Id,zone.DisplayName,lat,lon,point));
      }
      return result.ToArray();
    }
    static string LocalName(string name){
      switch(name){
        case "Moscow":return "Москва";
        case "Kaliningrad":return "Калининград";
        case "Samara":return "Самара";
        case "Astrakhan":return "Астрахань";
        case "Saratov":return "Саратов";
        case "Volgograd":return "Волгоград";
        case "Yekaterinburg":return "Екатеринбург";
        case "Omsk":return "Омск";
        case "Novosibirsk":return "Новосибирск";
        case "Barnaul":return "Барнаул";
        case "Tomsk":return "Томск";
        case "Krasnoyarsk":return "Красноярск";
        case "Irkutsk":return "Иркутск";
        case "Yakutsk":return "Якутск";
        case "Chita":return "Чита";
        case "Vladivostok":return "Владивосток";
        case "Magadan":return "Магадан";
        case "Sakhalin":return "Южно-Сахалинск";
        case "Kamchatka":return "Петропавловск-Камчатский";
        case "Srednekolymsk":return "Среднеколымск";
        case "Greenwich":return "Гринвич";
        case "London":return "Лондон";
        case "Berlin":return "Берлин";
        case "Paris":return "Париж";
        case "New York":return "Нью-Йорк";
        case "Los Angeles":return "Лос-Анджелес";
        case "Tokyo":return "Токио";
        case "Shanghai":return "Шанхай";
        case "Dubai":return "Дубай";
        default:return name;
      }
    }
  }

  internal sealed class LocationPicker:Panel {
    readonly Button[] sources;
    readonly TextBox latitude,longitude;
    readonly KotCoordinateField latitudeField,longitudeField;
    readonly ComboBox zones,cities;
    readonly Label zoneHint,cityHint;
    bool restoring,hasPoint;
    double pointLat,pointLon;
    LocationSource authority;
    int dpi=96;
    internal event Action Changed;
    internal LocationSource Source {get;private set;}
    internal LocationPicker(TextBox latitude,TextBox longitude,Preferences saved){
      this.latitude=latitude;this.longitude=longitude;
      Name="LocationPicker";Dock=DockStyle.Fill;Margin=new Padding(0);
      sources=new[]{MainForm.ActionButton("Координаты",MainForm.Panel,MainForm.Ink),
        MainForm.ActionButton("Часовой пояс",MainForm.Panel,MainForm.Ink),MainForm.ActionButton("Город",MainForm.Panel,MainForm.Ink)};
      string[] names={"LocationCoordinates","LocationTimeZone","LocationCity"};
      for(int i=0;i<sources.Length;i++){
        LocationSource source=(LocationSource)i;
        var b=sources[i];b.Name=names[i];b.Dock=DockStyle.None;
        b.Click+=(s,e)=>Choose(source);Controls.Add(b);
      }
      latitudeField=new KotCoordinateField(latitude,"Широта");
      longitudeField=new KotCoordinateField(longitude,"Долгота");
      latitudeField.Dock=longitudeField.Dock=DockStyle.None;
      cities=MakeCombo("CityPicker","Город России","Выбери город России");
      zones=MakeCombo("TimeZonePicker","Часовой пояс","Выбери часовой пояс");
      cities.Items.AddRange(LocationCatalog.Cities);zones.Items.AddRange(LocationCatalog.Zones);
      zoneHint=MainForm.LabelFor("",MainForm.Muted);zoneHint.Name="TimeZoneHint";zoneHint.Dock=DockStyle.None;
      cityHint=MainForm.LabelFor("",MainForm.Muted);cityHint.Name="CityMatchHint";cityHint.Dock=DockStyle.None;
      Controls.AddRange(new Control[]{latitudeField,longitudeField,zones,cities,zoneHint,cityHint});
      Restore(saved);
      zones.SelectedIndexChanged+=(s,e)=>Picked(LocationSource.TimeZone);
      cities.SelectedIndexChanged+=(s,e)=>Picked(LocationSource.City);
      zones.SelectionChangeCommitted+=(s,e)=>{if(authority!=LocationSource.TimeZone)Picked(LocationSource.TimeZone);};
      cities.SelectionChangeCommitted+=(s,e)=>{if(authority!=LocationSource.City)Picked(LocationSource.City);};
      latitude.TextChanged+=(s,e)=>CoordinatesChanged();longitude.TextChanged+=(s,e)=>CoordinatesChanged();
      Resize+=(s,e)=>Arrange();
    }
    internal void ShowBackdrop(){BackColor=zoneHint.BackColor=cityHint.BackColor=Color.Transparent;}
    static ComboBox MakeCombo(string name,string accessibility,string blank){return new KotDropDown(name,accessibility,blank);}
    static void SelectItem(ComboBox box,string id){
      int match=-1;
      if(!String.IsNullOrEmpty(id))
        for(int i=0;i<box.Items.Count;i++)if(((SolarPlace)box.Items[i]).Id==id){match=i;break;}
      box.SelectedIndex=match;
    }
    internal void Restore(Preferences saved){
      restoring=true;
      var input=saved.Location;
      var source=input!=null&&Enum.IsDefined(typeof(LocationSource),input.Source)?input.Source:LocationSource.Coordinates;
      authority=input==null?LocationSource.Coordinates:input.Authority??source;
      if(!Enum.IsDefined(typeof(LocationSource),authority))authority=LocationSource.Coordinates;
      hasPoint=saved.HasLocation&&Session.ValidLocation(saved.Latitude,saved.Longitude);
      pointLat=saved.Latitude;pointLon=saved.Longitude;
      var exactZone=authority==LocationSource.TimeZone&&input!=null?Array.Find(LocationCatalog.Zones,z=>z.Id==input.TimeZoneId):null;
      var exactCity=authority==LocationSource.City&&input!=null?Array.Find(LocationCatalog.Cities,c=>c.Id==input.CityId):null;
      if((authority==LocationSource.TimeZone&&exactZone==null)||(authority==LocationSource.City&&exactCity==null))
        authority=LocationSource.Coordinates;
      Sync(exactZone,exactCity,true);
      Choose(source);
      restoring=false;
    }
    void CoordinatesChanged(){
      if(restoring)return;
      authority=LocationSource.Coordinates;
      hasPoint=Manual(out pointLat,out pointLon);
      Sync(null,null,false);Notify();
    }
    void Picked(LocationSource source){
      if(restoring)return;
      var place=source==LocationSource.TimeZone?zones.SelectedItem as SolarPlace:cities.SelectedItem as SolarPlace;
      if(place==null)return;
      authority=source;hasPoint=true;pointLat=place.Latitude;pointLon=place.Longitude;
      if(source==LocationSource.TimeZone){
        var city=NearbyCity(place);
        // For a named reference city from our catalog, use the same point in both modes.
        if(city!=null&&String.Equals(place.Reference,city.Name,StringComparison.OrdinalIgnoreCase)){
          pointLat=city.Latitude;pointLon=city.Longitude;
        }
      }
      Sync(source==LocationSource.TimeZone?place:null,source==LocationSource.City?place:null,true);
      Notify();
    }
    SolarPlace NearbyCity(SolarPlace zone){
      return LocationCatalog.Closest(LocationCatalog.Cities,pointLat,pointLon,85,c=>{
        var cityZone=LocationCatalog.ZoneForCity(c);
        return cityZone!=null&&cityZone.Id==zone.Id;
      });
    }
    void Sync(SolarPlace zone,SolarPlace city,bool writeCoordinates){
      bool wasRestoring=restoring;restoring=true;
      try{
        if(hasPoint){
          if(city==null)city=zone!=null?NearbyCity(zone):LocationCatalog.Closest(LocationCatalog.Cities,pointLat,pointLon,70);
          if(zone==null&&city!=null)zone=LocationCatalog.ZoneForCity(city);
          if(zone==null)zone=LocationCatalog.Closest(LocationCatalog.Zones,pointLat,pointLon,double.PositiveInfinity);
        }
        SelectItem(zones,hasPoint&&zone!=null?zone.Id:null);
        SelectItem(cities,hasPoint&&city!=null?city.Id:null);
        if(writeCoordinates){
          latitude.Text=hasPoint?pointLat.ToString("G",CultureInfo.InvariantCulture):"";
          longitude.Text=hasPoint?pointLon.ToString("G",CultureInfo.InvariantCulture):"";
        }
        UpdateHint();
      }finally{restoring=wasRestoring;}
    }
    internal void Choose(LocationSource source){
      Source=source;
      latitudeField.Visible=longitudeField.Visible=source==LocationSource.Coordinates;
      zones.Visible=zoneHint.Visible=source==LocationSource.TimeZone;
      cities.Visible=cityHint.Visible=source==LocationSource.City;
      StyleSources();UpdateHint();Notify();
    }
    internal void StyleSources(){
      for(int i=0;i<sources.Length;i++){
        bool selected=i==(int)Source;
        ((KotButton)sources[i]).TabSelected=selected;
        sources[i].BackColor=UiPalette.Map(selected?Color.FromArgb(57,37,86):MainForm.Panel);
        sources[i].ForeColor=UiPalette.Map(selected?MainForm.Ink:MainForm.Muted);sources[i].Invalidate();
      }
    }
    void Notify(){if(!restoring&&Changed!=null)Changed();}
    internal bool HasHint {get{return Source==LocationSource.TimeZone?zoneHint.Text.Length>0:Source==LocationSource.City&&cityHint.Text.Length>0;}}
    void UpdateHint(){
      var selected=zones.SelectedItem as SolarPlace;
      zoneHint.Text=selected==null?"":
        authority==LocationSource.TimeZone?selected.Reference+" · примерное время":
        authority==LocationSource.City?"Расчёт по выбранному городу.":
        "Ближайший пояс. Расчёт по введённым координатам.";
      cityHint.Text=!hasPoint?"":
        cities.SelectedItem==null?"Поблизости нет города из списка России.":
        authority==LocationSource.City?"":
        "Ближайший город. Точка расчёта не изменена.";
    }
    internal void ScaleLayout(int value){dpi=value;Arrange();}
    int P(int n){return (int)Math.Round(dpi*n/96.0);}
    void Arrange(){
      int w=ClientSize.Width;
      if(w<10)return;
      bool wide=w>=P(800);
      int gap=P(6),width=Math.Max(1,((wide?w/2:w)-6-2*gap)/3);
      int left=wide?w/2+3:3,top=P(wide?14:51);
      for(int i=0;i<3;i++)sources[i].SetBounds(3+i*(width+gap),P(wide?16:5),width,P(40));
      int optionWidth=Math.Max(1,w-left-3);
      int fieldWidth=Math.Max(1,(optionWidth-gap)/2);
      latitudeField.SetBounds(left,top,fieldWidth,P(44));
      longitudeField.SetBounds(left+fieldWidth+gap,top,fieldWidth,P(44));
      foreach(var box in new[]{zones,cities}){
        // Native DropDownList height includes the non-client border.
        int height=sources[0].Height;
        box.ItemHeight=height-2*(SystemInformation.Border3DSize.Height+1);
        box.DropDownHeight=P(290);box.DropDownWidth=Math.Max(optionWidth,Math.Min(P(490),Screen.FromControl(this).WorkingArea.Width-P(10)));
        box.SetBounds(left,wide?sources[0].Top:top,optionWidth,height);
      }
      zoneHint.SetBounds(3,cities.Bottom+P(2),w-6,P(26));cityHint.Bounds=zoneHint.Bounds;
    }
    static bool Number(string text,out double n){
      return Double.TryParse(text.Trim().Replace(',','.'),NumberStyles.Float,CultureInfo.InvariantCulture,out n)&&!Double.IsNaN(n)&&!Double.IsInfinity(n);
    }
    bool Manual(out double a,out double b){a=b=0;return Number(latitude.Text,out a)&&Number(longitude.Text,out b)&&Session.ValidLocation(a,b);}

    internal bool Read(out double latitude,out double longitude){
      latitude=pointLat;longitude=pointLon;return hasPoint;
    }
    internal LocationInput Snapshot(){
      double a,b;bool valid=Manual(out a,out b);
      return new LocationInput{Source=Source,Authority=authority,ManualLatitude=valid?(double?)a:null,ManualLongitude=valid?(double?)b:null,
        TimeZoneId=zones.SelectedItem==null?null:((SolarPlace)zones.SelectedItem).Id,
        CityId=cities.SelectedItem==null?null:((SolarPlace)cities.SelectedItem).Id};
    }
    internal string NeedLocation {get{return Source==LocationSource.Coordinates?"Введи широту и долготу.":Source==LocationSource.City?"Выбери город России.":"Выбери часовой пояс.";}}
    internal string PreviewNote {get{
      var place=authority==LocationSource.TimeZone?zones.SelectedItem as SolarPlace:cities.SelectedItem as SolarPlace;
      return authority==LocationSource.Coordinates||place==null?"":
        authority==LocationSource.City?"По солнцу · "+place.Name:"По опорной точке · "+place.Reference;
    }}
    internal void FocusEntry(){
      if(Source==LocationSource.Coordinates)latitude.Focus();
      else if(Source==LocationSource.City)cities.Focus();
      else zones.Focus();
    }
  }
}
