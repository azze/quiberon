extends RefCounted

const PRESETS = {"Line infantry":"infantry","Grenadiers":"prussian_grenadiers","Light infantry":"revolutionary_rifles","Militia":"commonwealth_militia","Melee infantry":"commonwealth_scythemen","Cavalry":"cavalry","Artillery":"artillery"}
const WEAPONS = {"musket":"infantry","rifle":"revolutionary_rifles","girardoni":"austrian_girardoni_jagers","round_shot":"artillery","shell":"russian_licorne","rocket":"hanover_rocket_artillery"}
const ROLES = {"infantry":["line","assault","militia","anchor","skirmisher","rifles"],"cavalry":["cavalry","light_cavalry","shock_cavalry"],"artillery":["artillery"]}
const TRAITS = {"infantry":["","drill","aimed","prestige","woodland"],"cavalry":["","exploit"],"artillery":["","rapid"]}
const NOTES = {
    "":"Uses the base stats below. Traits are optional.",
    "drill":"Good cohesion speeds reloads and formation changes and reduces manoeuvre losses.",
    "aimed":"Stationary, cohesive troops gain accuracy with a clear view of the target.",
    "prestige":"Steady troops with high morale support nearby allies.",
    "woodland":"Woodland specialist. Tune the forest modifiers under Terrain.",
    "exploit":"Faster impacts against unprepared, wavering or disordered enemies.",
    "rapid":"Uses the horse artillery setup and limber timings. Adjust under Mobility."
}
const MOVEMENT = [
    ["speed","Speed · m/s",.1,20,.01],["turnRate","Turning · rad/s",.05,6,.01],
    ["formationTime","Reform time ×",.1,5,.01],["manoeuvreLoss","Manoeuvre loss ×"],["slopeLoss","Slope loss ×"]]
const MORALE = [
    ["initialMorale","Starting morale",0,100,1],["discipline","Discipline ×",.1,5,.01],
    ["recovery","Recovery ×"],["shockResistance","Shock resistance ×"],["defensiveResolve","Defensive resolve ×"]]
const MELEE = [
    ["meleeSkill","Melee skill",1,20,1],["woodlandMelee","Woodland skill ±",-10,10,1],
    ["meleeShock","Melee shock ×"],["pursuit","Pursuit ×"],["impactLossScale","Impact losses ×"]]
const TERRAIN = [
    ["forestSlow","Forest slowdown ×",.05,5,.01],["forestLoss","Forest disorder ×"],
    ["concealment","Concealment ×",.05,5,.01],["forestVision","Vision penalty ×"],
    ["forestFire","Firing penalty ×"],["forestAim","Aiming penalty ×"],["forestAccuracy","Accuracy ×"],
    ["forestImpact","Impact ×"],["forestMeleeShock","Melee shock ×"]]

# Godot's JSON parser returns floating point even for integer fields.
static func normalize(unit: Dictionary) -> Dictionary:
    for key in ["strength","guns","meleeSkill","woodlandMelee"]: unit[key] = int(unit[key])
    if unit.weapon != null: unit.weapon.magazineCapacity = int(unit.weapon.magazineCapacity)
    for key in ["displayName","skirmisher","meleeOnly","citizen"]: unit.erase(key)
    return unit

static func encode(unit: Dictionary) -> String:
    return JSON.stringify({"version":1,"unit":normalize(unit.duplicate(true))},"",true,true)

static func loose(unit: Dictionary) -> bool:
    return unit.role in ["skirmisher","rifles"]

static func companies(unit: Dictionary) -> bool:
    return not loose(unit) and (unit.role=="line" or "grenadier" in unit.tags)

static func reorganize(unit: Dictionary) -> void:
    if unit.category != "infantry": return
    if loose(unit):
        unit.formations = ["skirmish"]
        if unit.weapon and unit.weapon.id in ["rifle","girardoni"]:
            unit.formations.append_array(["line","column"])
    elif companies(unit):
        unit.formations = ["line","column","square"]
    else:
        unit.formations = ["line","column"]
    if unit.defaultFormation not in unit.formations: unit.defaultFormation = unit.formations[0]

static func set_weapon(unit: Dictionary, key: String, units: Dictionary) -> void:
    if key == "":
        unit.weapon = null
        unit.role = "assault"
        if unit.trait == "aimed": unit.trait = ""
        unit.visualProfile = "commonwealth_scythemen"
        reorganize(unit)
        return
    var preset: Dictionary = units[WEAPONS[key]]
    unit.weapon = preset.weapon.duplicate(true)
    if key == "girardoni" and not loose(unit):
        unit.role = "skirmisher"
        unit.defaultFormation = "skirmish"
    if loose(unit):
        reorganize(unit)
    if unit.category == "artillery":
        unit.canisterRange = preset.canisterRange
        unit.projectilePower = preset.projectilePower
        unit.visualProfile = preset.visualProfile
    elif unit.visualProfile == "commonwealth_scythemen": unit.visualProfile = preset.visualProfile
