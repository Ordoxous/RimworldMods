# Generates mod/Patches/MinifiableModBuildings.xml from the table below: pwsh -File tools/MinifiableModBuildings.ps1
# Row: group (the setting) | packageId ("" = Core) | defName | storage category | mass to add when the mod sets none ("" = it has one)
# Candidates came from ordo/building_defs minifiable=false on the full mod list.
param([string]$Out = (Join-Path $PSScriptRoot "../mod/Patches/MinifiableModBuildings.xml"))
$rows = @'
MinifiableModMachines|vanillaexpanded.gravship|VGE_AstrofuelGenerator|BuildingsPower|40
MinifiableModMachines|vanillaexpanded.gravship|VGE_IndustrialAstrofuelGenerator|BuildingsPower|80
MinifiableModMachines|vanillaexpanded.gravship|VGE_AstrofuelSynthesizer|BuildingsProduction|80
MinifiableModMachines|vanillaexpanded.gravship|VGE_AstrofuelTap|BuildingsMisc|10
MinifiableModMachines|vanillaexpanded.gravship|VGE_AstrofuelDrain|BuildingsMisc|10
MinifiableModMachines|vanillaexpanded.gravship|VGE_SmallOxygenTank|BuildingsMisc|
MinifiableModMachines|vanillaexpanded.gravship|VGE_LargeOxygenTank|BuildingsMisc|
MinifiableModMachines|vanillaexpanded.gravship|VGE_OxygenHarvester|BuildingsMisc|35
MinifiableModMachines|vanillaexpanded.gravship|VGE_LifeSupportSystem|BuildingsMisc|35
MinifiableModMachines|vanillaexpanded.gravship|VGE_IndustrialOxygenPump|BuildingsMisc|20
MinifiableModMachines|vanillaexpanded.gravship|VGE_OxygenCanisterFiller|BuildingsMisc|15
MinifiableModMachines|vanillaexpanded.gravship|VGE_OxygenCanisterEmptier|BuildingsMisc|15
MinifiableModMachines|vanillaexpanded.gravship|VGE_SmallHeatsink|BuildingsTemperature|
MinifiableModMachines|vanillaexpanded.gravship|VGE_LargeHeatsink|BuildingsTemperature|
MinifiableModMachines|vanillaexpanded.gravship|VGE_GravheatAbsorber|BuildingsTemperature|
MinifiableModMachines|vanillaexpanded.gravship|VGE_EngineeringConsole|BuildingsMisc|40
MinifiableModMachines|vanillaexpanded.gravship|VGE_CommsTerminal|BuildingsMisc|
MinifiableModMachines|vanillaexpanded.gravship|VGE_GravshipScannerCluster|BuildingsMisc|60
MinifiableModMachines|vanillaexpanded.gravship|VGE_TargetingTerminal|BuildingsMisc|15
MinifiableModMachines|vanillaexpanded.gravship|VGE_Agrocell|BuildingsProduction|30
MinifiableModMachines|vanillaexpanded.gravship|VGE_AmmoBox_GaussShell|BuildingsMisc|15
MinifiableModMachines|vanillaexpanded.gravship2|VGE_AuxiliaryOxygenTank|BuildingsMisc|
MinifiableModMachines|vanillaexpanded.gravship2|VGE_TargetingConsole|BuildingsMisc|40
MinifiableModMachines|vanillaexpanded.gravship2|VGE_AstrofuelPodLauncher|BuildingsMisc|25
MinifiableModMachines|vanillaexpanded.vfepower|VFE_AdvancedSolarGenerator|BuildingsPower|80
MinifiableModMachines|vanillaexpanded.vfepower|VFE_AdvancedWindTurbine|BuildingsPower|50
MinifiableModMachines|vanillaexpanded.vfepower|VPE_NuclearGenerator|BuildingsPower|200
MinifiableModMachines|oskarpotocki.vanillafactionsexpanded.settlersmodule|Windmill|BuildingsPower|50
MinifiableModMachines|vanillaexpanded.vfeproduction|VFE_TableStoveLarge|BuildingsProduction|
MinifiableModMachines|vanillaexpanded.vfeproduction|VFE_TableMachiningLarge|BuildingsProduction|
MinifiableModMachines|vanillaexpanded.vfeproduction|VFE_TableSmithyLarge|BuildingsProduction|
MinifiableModMachines|vanillaexpanded.vfeproduction|VFE_TableTailorLarge|BuildingsProduction|
MinifiableModMachines|vanillaexpanded.temperature|VTE_ACCompressor|BuildingsTemperature|15
MinifiableModMachines|vanillaexpanded.temperature|VTE_ACUnit|BuildingsTemperature|8
MinifiableModMachines|vanillaexpanded.temperature|VTE_LargeACCompressor|BuildingsTemperature|35
MinifiableModMachines|vanillaexpanded.temperature|VTE_IndustrialCooler|BuildingsTemperature|20
MinifiableModMachines|vanillaexpanded.temperature|VTE_IndustrialHeater|BuildingsTemperature|20
MinifiableModMachines|vanillaexpanded.temperature|VTE_WallHeater|BuildingsTemperature|6
MinifiableModMachines|vanillaexpanded.vchemfuele|PS_ChemfuelTank|BuildingsMisc|
MinifiableModMachines|vanillaexpanded.vchemfuele|PS_DeepchemTank|BuildingsMisc|
MinifiableModMachines|vanillaexpanded.vchemfuele|PS_DeepchemRefinery|BuildingsProduction|60
MinifiableModMachines|vanillaracesexpanded.android|VREA_NeutroTank|BuildingsMisc|
MinifiableModMachines|vanillaracesexpanded.android|VREA_SubcorePolyanalyzer|BuildingsProduction|
MinifiableModMachines|vanillaracesexpanded.android|VREA_AndroidStand|BuildingsMisc|15
MinifiableModMachines|vanillaracesexpanded.sanguophage|VRE_HemogenVat|BuildingsMisc|
MinifiableModMachines|vanillaracesexpanded.sanguophage|VRE_Draincasket|BuildingsMisc|
MinifiableModMachines|vanillaexpanded.recycling|VRecyclingE_AlloypackSplitter|BuildingsProduction|60
MinifiableModMachines|vanillaexpanded.recycling|VRecyclingE_GarbageCompactor|BuildingsProduction|60
MinifiableModMachines|jazzberry.burntrash|TrashBurningGenerator|BuildingsPower|40
MinifiableModMachines|jazzberry.burntrash|IndustrialTrashBurningGenerator|BuildingsPower|80
MinifiableModMachines|veltaris.spacesolar|AV_SolarPanel_small|BuildingsPower|15
MinifiableModMachines|veltaris.spacesolar|AV_SolarPanel_wide|BuildingsPower|20
MinifiableModMachines|veltaris.mechtech|AV_BandNode_Chemfuel|BuildingsMisc|
MinifiableModMachines|veltaris.mechtech|AV_BandNode_Neutroamine|BuildingsMisc|
MinifiableModMachines|sarg.alphamechs|AM_BeamcasterBandNode|BuildingsMisc|
MinifiableModMachines|sarg.alphamechs|AM_GreaterBandNode|BuildingsMisc|
MinifiableModMachines|mortis.apexmechanoids|APM_RepairStation_Small|BuildingsMisc|
MinifiableModMachines|mortis.apexmechanoids|APM_RepairStation_Advanced|BuildingsMisc|
MinifiableModMachines|sbz.mechanoidbench|sbz_MechanoidBench|BuildingsProduction|
MinifiableModMachines|vanillaquestsexpanded.dronefactory|VQE_DroneTinkeringBench|BuildingsProduction|
MinifiableModMachines|oskarpotocki.vfe.pirates|VFEP_WarcasketFoundry|BuildingsProduction|100
MinifiableModMachines|als.biotechgravship|BfG_SubcoreEncoder|BuildingsProduction|
MinifiableModMachines|als.biotechgravship|BfG_ToxifierGenerator|BuildingsPower|
MinifiableModMachines|sarg.alphabiomes|AB_MycoticCollector|BuildingsProduction|30
MinifiableModMachines|sarg.alphabiomes|AB_NeutroamineSynthetizer|BuildingsProduction|30
MinifiableModMachines|sarg.alphabiomes|AB_MechanoidReceiver|BuildingsMisc|30
MinifiableModMachines|sarg.alphabiomes|AB_PropaneStorage|BuildingsMisc|
MinifiableModMachines|sarg.alphabiomes|AB_AlcyoniteSolar|BuildingsPower|60
MinifiableModMachines|sarg.alphabiomes|AB_AlcyoniteSolar_Advanced|BuildingsPower|80
MinifiableModMachines|sarg.alphabiomes|AB_BoneDistillery|BuildingsProduction|35
MinifiableModMachines|reel.turretpipeline|REEL_AmmoTank|BuildingsMisc|
MinifiableModMachines|oskarpotocki.vfe.deserters|VFED_AmmoBox_Autocannon|BuildingsMisc|
MinifiableModMachines|oskarpotocki.vfe.deserters|VFED_AmmoBox_Missile|BuildingsMisc|
MinifiableModMachines|oskarpotocki.vfe.deserters|VFED_AmmoBox_UraniumSlug|BuildingsMisc|
MinifiableModDecor|vanillaexpanded.vfecore|Joy_PunchingBag|BuildingsJoy|
MinifiableModDecor|vanillaexpanded.vcookestews|VCE_StewPot|BuildingsProduction|10
MinifiableModDecor|vanillaracesexpanded.waster|VRE_BurnBarrel|BuildingsMisc|10
MinifiableModDecor|oskarpotocki.vfe.medieval2|VFEM2_Hearth|BuildingsFurniture|
MinifiableModDecor|oskarpotocki.vfe.medieval2|VFEM2_HearthDarklight|BuildingsFurniture|
MinifiableModDecor|ludeon.rimworld.ideology|Autobong|BuildingsMisc|20
MinifiableModDecor|ludeon.rimworld.ideology|Reliquary|BuildingsMisc|
MinifiableModDecor||SteleLarge|BuildingsMisc|60
MinifiableModDecor||SteleGrand|BuildingsMisc|120
MinifiableModDecor|oskarpotocki.vfe.empire|VFEE_SteleSmall|BuildingsMisc|25
MinifiableModDecor|sarg.alphapropsparks|VFEPD_AP_ParkBench_Functional|BuildingsFurniture|
MinifiableModDecor|sarg.alphapropsparks|VFEPD_AP_SimpleParkBench_Functional|BuildingsFurniture|
MinifiableModDecor|sarg.alphapropsparks|VFEPD_AP_StoneBench_Functional|BuildingsFurniture|
MinifiableModDecor|gm.hotspring|GM_LanternJapanese|BuildingsFurniture|4
MinifiableModDecor|gm.hotspring|GM_PoolLounger|BuildingsFurniture|
MinifiableModDecor|gm.hotspring|GM_PoolPropBench|BuildingsJoy|
MinifiableModDecor|finch.blood|DevDesigner_RusticBloodTorchLamp|BuildingsFurniture|4
MinifiableModDecor|sarg.alphamemes|AM_TeaCeremonyTable|BuildingsFurniture|
MinifiableModDecor|sarg.alphamemes|AM_BaptismalFont|BuildingsMisc|
MinifiableModDecor|sarg.alphamemes|AM_GrogDispenser|BuildingsProduction|60
MinifiableDbhTanks|dubwise.dubsbadhygiene|WaterTankSmall|BuildingsMisc|15
MinifiableDbhTanks|dubwise.dubsbadhygiene|WaterTowerS|BuildingsMisc|40
MinifiableDbhTanks|dubwise.dubsbadhygiene|WaterTowerL|BuildingsMisc|80
MinifiableDbhTanks|dubwise.dubsbadhygiene|SewageSepticTank|BuildingsMisc|40
MinifiableDbhTanks|dubwise.dubsbadhygiene|WaterTreatment|BuildingsMisc|30
MinifiableDbhTanks|dubwise.dubsbadhygiene|SewageTreatment|BuildingsMisc|120
MinifiableDbhTanks|dubwise.dubsbadhygiene|SolarHeater|BuildingsMisc|40
MinifiableDbhTanks|dubwise.dubsbadhygiene|GeothermHeater|BuildingsMisc|35
MinifiableDbhTanks|dubwise.dubsbadhygiene|PumpingStation|BuildingsMisc|30
MinifiableHeavyTurrets||Turret_Autocannon|BuildingsSecurity|
MinifiableHeavyTurrets||Turret_Sniper|BuildingsSecurity|
MinifiableHeavyTurrets||Turret_RocketswarmLauncher|BuildingsSecurity|
MinifiableHeavyTurrets|vanillaexpanded.vfesecurity|VFES_Turret_AntiAir|BuildingsSecurity|
MinifiableHeavyTurrets|vanillaexpanded.vfesecurity|VFES_Turret_Ballista|BuildingsSecurity|
MinifiableHeavyTurrets|vanillaexpanded.vfesecurity|VFES_Turret_Catapult|BuildingsSecurity|
MinifiableHeavyTurrets|vanillaexpanded.vfesecurity|VFES_Turret_TeslaBlaster|BuildingsSecurity|
MinifiableHeavyTurrets|oskarpotocki.vfe.deserters|VFED_Turret_Kontarion|BuildingsSecurity|
MinifiableHeavyTurrets|oskarpotocki.vfe.deserters|VFED_Turret_Onager|BuildingsSecurity|
MinifiableHeavyTurrets|oskarpotocki.vfe.deserters|VFED_Turret_Palintone|BuildingsSecurity|
MinifiableHeavyTurrets|vanillaexpanded.gravship|VGE_PointDefenseTurret|BuildingsSecurity|80
MinifiableHeavyTurrets|vanillaexpanded.gravship|VGE_GaussGun|BuildingsSecurity|100
MinifiableHeavyTurrets|vanillaexpanded.gravship|VGE_AnticraftCaster|BuildingsSecurity|80
MinifiableHeavyTurrets|vanillaexpanded.gravship|VGE_JavelinPod|BuildingsSecurity|80
MinifiableHeavyTurrets|vanillaexpanded.gravship2|VGE_GravshipAutocannonTurret|BuildingsSecurity|25
MinifiableHeavyTurrets|vanillaexpanded.gravship2|VGE_GravshipMinigunTurret|BuildingsSecurity|25
MinifiableHeavyTurrets|vanillaexpanded.gravship2|VGE_GravshipUraniumSlugTurret|BuildingsSecurity|25
MinifiableHeavyTurrets|vanillaexpanded.gravship2|VGE_GaussHowitzer|BuildingsSecurity|200
MinifiableHeavyTurrets|vanillaexpanded.gravship2|VGE_JavelinLauncher|BuildingsSecurity|200
MinifiableHeavyTurrets|vanillaexpanded.gravship2|VGE_AnticraftEmitter|BuildingsSecurity|200
'@ -split "`n" | ? { $_.Trim() } | % { $p = $_.Trim().Split('|'); [pscustomobject]@{ Group = $p[0]; Mod = $p[1]; Def = $p[2]; Cat = $p[3]; Mass = $p[4] } }

$comments = @{
  MinifiableModMachines = 'Machines, tanks, generators and benches whose vanilla or Miniaturization counterparts can be moved'
  MinifiableModDecor = 'Small decor, lights, joy and ritual pieces'
  MinifiableDbhTanks = "Dubs Bad Hygiene's tanks, towers, treatment plants and water heaters. Wells, intakes and outlets stay put: they depend on what's under them"
  MinifiableHeavyTurrets = 'Turrets vanilla leaves fixed on purpose (only the mini-turret and mortar move), and the VFE Security, Deserters and VGE ones'
}

function Ops($defs) {
  $sb = [System.Text.StringBuilder]::new()
  # VGE nulls both on purpose (<minifiedDef IsNull="True"/>); a node marked so loads as null whatever is added to it.
  # thingCategories keeps out the parent's list instead (GravshipComponentBase's BuildingsMisc), so it isn't listed twice
  $all = ($defs | % { "defName=`"$($_.Def)`"" }) -join " or "
  [void]$sb.Append(@"
                <Operation Class="PatchOperationRemove">
                  <success>Always</success>
                  <xpath>Defs/ThingDef[$all]/minifiedDef[@IsNull="True"]</xpath>
                </Operation>
                <Operation Class="PatchOperationAttributeSet">
                  <success>Always</success>
                  <xpath>Defs/ThingDef[$all]/thingCategories[@IsNull="True"]</xpath>
                  <attribute>Inherit</attribute>
                  <value>False</value>
                </Operation>
                <Operation Class="PatchOperationAttributeRemove">
                  <success>Always</success>
                  <xpath>Defs/ThingDef[$all]/thingCategories[@IsNull="True"]</xpath>
                  <attribute>IsNull</attribute>
                </Operation>

"@)
  foreach ($cat in ($defs | Group-Object Cat)) {
    $names = ($cat.Group | % { "defName=`"$($_.Def)`"" }) -join " or`n                    "
    [void]$sb.Append(@"
                <Operation Class="XmlExtensions.PatchOperationSafeAdd">
                  <xpath>
                    Defs/ThingDef[
                    $names
                    ]
                  </xpath>
                  <compare>Both</compare>
                  <value>
                    <minifiedDef>MinifiedThing</minifiedDef>
                    <thingCategories>
                      <li>$($cat.Name)</li>
                    </thingCategories>
                  </value>
                </Operation>
                <Operation Class="PatchOperationAddModExtension">
                  <xpath>
                    Defs/ThingDef[
                    $names
                    ]
                  </xpath>
                  <value>
                    <li Class="Ordo.Tweaks.IdleWhileBoxed"/>
                  </value>
                </Operation>

"@)
  }
  foreach ($mass in ($defs | ? Mass | Group-Object Mass)) {
    $names = ($mass.Group | % { "defName=`"$($_.Def)`"" }) -join " or "
    [void]$sb.Append(@"
                <Operation Class="XmlExtensions.PatchOperationSafeAdd">
                  <xpath>Defs/ThingDef[$names]</xpath>
                  <compare>Name</compare>
                  <value>
                    <statBases>
                      <Mass>$($mass.Name)</Mass>
                    </statBases>
                  </value>
                </Operation>

"@)
  }
  # As Miniaturization does: raiders don't carry off an uninstalled machine. Small decor stays stealable
  $keep = $defs | ? Group -ne 'MinifiableModDecor'
  if ($keep) {
    $names = ($keep | % { "defName=`"$($_.Def)`"" }) -join " or`n                    "
    [void]$sb.Append(@"
                <Operation Class="XmlExtensions.PatchOperationSafeAdd">
                  <xpath>
                    Defs/ThingDef[
                    $names
                    ]
                  </xpath>
                  <compare>Name</compare>
                  <value>
                    <stealable>false</stealable>
                  </value>
                </Operation>

"@)
  }
  $sb.ToString().TrimEnd() + "`n"
}

$xml = [System.Text.StringBuilder]::new()
[void]$xml.Append(@"
<?xml version="1.0" encoding="utf-8" ?>

<!-- Generated by tools/MinifiableModBuildings.ps1, edit its table instead; each def gets minifiedDef, a storage category and, when its mod sets none, a mass
     (1.7 errors on anything haulable without one; compared by name, so an upstream mass wins). Every def came
     from ordo/building_defs minifiable=false on the full mod list, 2026-12-15. -->
<Patch>

  <!-- Off with the "Mod compatibility" category toggle -->
  <Operation Class="XmlExtensions.OptionalPatch">
    <modId>Ordo.Tweaks</modId>
    <key>ModCompatibility</key>
    <defaultValue>true</defaultValue>
    <caseTrue>

"@)
foreach ($group in ($rows | Group-Object Group)) {
  [void]$xml.Append(@"
      <!-- $($comments[$group.Name]) -->
      <Operation Class="XmlExtensions.OptionalPatch">
        <modId>Ordo.Tweaks</modId>
        <key>$($group.Name)</key>
        <defaultValue>true</defaultValue>
        <caseTrue>

"@)
  foreach ($mod in ($group.Group | Group-Object Mod)) {
    if ($mod.Name -eq '') {
      [void]$xml.Append((((Ops $mod.Group) -split "`n") | % { $_ -replace '^      ', '' }) -join "`n")
      [void]$xml.Append("`n")
      continue
    }
    [void]$xml.Append(@"
          <Operation Class="XmlExtensions.FindMod">
            <mods>
              <li>$($mod.Name)</li>
            </mods>
            <packageId>true</packageId>
            <caseTrue>
$(Ops $mod.Group)            </caseTrue>
          </Operation>


"@)
  }
  [void]$xml.Append(@"
        </caseTrue>
      </Operation>

"@)
}
[void]$xml.Append(@"
    </caseTrue>
  </Operation>

</Patch>
"@)
$text = $xml.ToString() -replace "`r", '' -replace "\n{3,}", "`n`n"
[System.IO.File]::WriteAllText($Out, $text, [System.Text.UTF8Encoding]::new($true))
$rows | Group-Object Group | % { "$($_.Name): $($_.Count)" }
[xml](Get-Content $Out -Raw) | Out-Null; 'valid xml'
