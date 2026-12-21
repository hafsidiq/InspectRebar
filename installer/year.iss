; one Revit year: the add-in folder + its manifest (included three times by InspectRebar.iss)
Source: "{#PublishDir}\*.dll"; DestDir: "{userappdata}\Autodesk\Revit\Addins\{#Year}\InspectRebar"; Tasks: r{#Year}; Flags: ignoreversion
Source: "{#PublishDir}\*.json"; DestDir: "{userappdata}\Autodesk\Revit\Addins\{#Year}\InspectRebar"; Tasks: r{#Year}; Flags: ignoreversion skipifsourcedoesntexist
Source: "{#PublishDir}\InspectRebar.addin"; DestDir: "{userappdata}\Autodesk\Revit\Addins\{#Year}"; Tasks: r{#Year}; Flags: ignoreversion
