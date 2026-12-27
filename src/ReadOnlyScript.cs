using System;
using System.Collections.Generic;
using System.Linq;
using System.Management.Automation;
using System.Management.Automation.Language;
using System.Text.RegularExpressions;

namespace HeyPC
{
    /// <summary>
    /// Tells whether a PowerShell script only looks and changes nothing. It is a list of what is allowed, read with the
    /// parser of PowerShell itself: everything unknown counts as a change, and then the user is asked.
    /// </summary>
    public static class ReadOnlyScript
    {
        static readonly HashSet<string> Commands = Set(
            "Get-ChildItem gci ls dir Get-Item gi Get-ItemProperty gp Get-ItemPropertyValue Test-Path Resolve-Path Join-Path Split-Path Get-Location Get-PSDrive Get-Volume Get-Disk Get-PhysicalDisk Get-Partition " +
            "Get-Content gc cat type Select-String sls Get-FileHash Import-Csv " +
            "Get-Process gps ps Get-Service gsv Get-Date Get-ComputerInfo Get-CimInstance Get-WmiObject gwmi Get-HotFix Get-Counter Get-WinEvent Get-EventLog Get-Culture Get-TimeZone Get-UICulture Get-StartApps Get-AppxPackage " +
            "Get-NetAdapter Get-NetIPAddress Get-NetIPConfiguration Get-NetConnectionProfile Get-Printer Get-PnpDevice Get-ScheduledTask Get-Random Get-Unique Get-Member gm Get-Host " +
            "Select-Object select Where-Object where ? Sort-Object sort Group-Object group Measure-Object measure ForEach-Object foreach % Compare-Object New-TimeSpan " +
            "Format-Table ft Format-List fl Format-Wide fw Out-String ConvertTo-Json ConvertTo-Csv ConvertFrom-Json ConvertFrom-Csv Write-Output echo write Write-Host");
        // No Replace: a file has one, too, and it overwrites another file.
        static readonly HashSet<string> Methods = Set("ToString Substring Split Trim TrimStart TrimEnd StartsWith EndsWith Contains IndexOf ToLower ToUpper PadLeft PadRight AddDays AddHours AddMinutes AddMonths AddYears Round Floor Ceiling Min Max Abs ToShortDateString ToShortTimeString GetEnumerator");
        static readonly HashSet<string> Types = Set("math datetime timespan int int32 long int64 double decimal string bool array pscustomobject ordered regex");
        static readonly HashSet<string> Environment = Set("USERPROFILE HOMEPATH WINDIR SystemRoot SystemDrive COMPUTERNAME USERNAME PUBLIC ProgramFiles ProgramData OneDrive NUMBER_OF_PROCESSORS OS");
        // Another PC would learn who is asking. A prefix of these is enough for PowerShell.
        static readonly string[] Elsewhere = { "ComputerName", "CimSession", "Session", "Credential", "Wait", "ResourceUri", "PSSession" };
        // Passwords, keys and signed-in browsers: not without asking, because the output goes to Claude.
        const string Private = @"passwor|passwd|kennwort|credential|secret|token|cookie|login data|wallet|\bkey|\.ssh|\.gnupg|\.aws|\.env\b|\.claude|\.git-|\.pem|\.pfx|\.kdbx|id_rsa|appdata|env:|cert:|\bSAM\b|unattend|history|clipboard|https?:|ftp:";

        static HashSet<string> Set(string words)
        {
            return new HashSet<string>(words.Split(' '), StringComparer.OrdinalIgnoreCase);
        }

        public static bool Check(string script)
        {
            Token[] tokens;
            ParseError[] errors;
            ScriptBlockAst tree;
            try { tree = Parser.ParseInput(script ?? "", out tokens, out errors); }
            catch (Exception) { return false; }
            if (errors.Length > 0 || (script ?? "").Length > 4000) return false;
            string withoutHome = Regex.Replace(script, @"\$env:(\w+)", m => Environment.Contains(m.Groups[1].Value) ? "" : m.Value, RegexOptions.IgnoreCase);
            if (Regex.IsMatch(withoutHome, Private, RegexOptions.IgnoreCase) || script.Contains(@"\\") || script.Contains("//")) return false;
            return tree.FindAll(a => true, true).All(Allowed) && tree.FindAll(a => a is CommandAst, true).Any();
        }

        static bool Allowed(Ast a)
        {
            var command = a as CommandAst;
            if (command != null) return Allowed(command);
            var call = a as InvokeMemberExpressionAst;
            if (call != null) return Constant(call.Member, Methods) && (!call.Static || call.Expression is TypeExpressionAst);
            var member = a as MemberExpressionAst;
            if (member != null) return true; // only reads, and what is created or called is checked by itself
            var type = a as TypeExpressionAst;
            if (type != null) return Types.Contains(type.TypeName.FullName);
            var constraint = a as TypeConstraintAst;
            if (constraint != null) return Types.Contains(constraint.TypeName.FullName);
            var variable = a as VariableExpressionAst;
            if (variable != null)
            {
                VariablePath p = variable.VariablePath;
                // ${C:\file} is a file, and @x hides the parameters.
                return !variable.Splatted && (p.IsVariable && !p.IsGlobal && !p.IsScript || p.IsDriveQualified && p.DriveName.Equals("env", StringComparison.OrdinalIgnoreCase) && Environment.Contains(p.UserPath.Substring(4)));
            }
            var assign = a as AssignmentStatementAst;
            if (assign != null)
            {
                var left = assign.Left as VariableExpressionAst;
                return left != null && left.VariablePath.IsVariable && !Regex.IsMatch(left.VariablePath.UserPath, "Preference$|^PS|^OFS$", RegexOptions.IgnoreCase);
            }
            var text = a as StringConstantExpressionAst;
            // Pieces of an address of another PC
            if (text != null) return !Regex.IsMatch(text.Value, @"^[\\/]+$|^[\\/]{2}");
            var file = a as FileRedirectionAst;
            if (file != null) return file.Location is VariableExpressionAst && ((VariableExpressionAst)file.Location).VariablePath.UserPath.Equals("null", StringComparison.OrdinalIgnoreCase);
            // "$file.IsReadOnly++" would change the file.
            var unary = a as UnaryExpressionAst;
            if (unary != null) return !Regex.IsMatch(unary.TokenKind.ToString(), "PlusPlus|MinusMinus") || unary.Child is VariableExpressionAst;
            var binary = a as BinaryExpressionAst;
            if (binary != null) return binary.Operator != TokenKind.Format || !binary.Left.ToString().Contains("{0}{0}");
            return a is ScriptBlockAst || a is NamedBlockAst || a is PipelineAst || a is CommandExpressionAst || a is CommandParameterAst || a is ExpandableStringExpressionAst || a is ConstantExpressionAst
                || a is ScriptBlockExpressionAst || a is SubExpressionAst || a is ParenExpressionAst || a is ArrayExpressionAst || a is ArrayLiteralAst || a is HashtableAst || a is IndexExpressionAst
                || a is IfStatementAst || a is ForEachStatementAst || a is StatementBlockAst || a is ConvertExpressionAst || a is MergingRedirectionAst;
        }

        static bool Allowed(CommandAst c)
        {
            string name = c.GetCommandName();
            if (name == null || !Commands.Contains(name) || c.InvocationOperator != TokenKind.Unknown) return false;
            foreach (var p in c.CommandElements.OfType<CommandParameterAst>())
                if (Elsewhere.Any(e => e.StartsWith(p.ParameterName, StringComparison.OrdinalIgnoreCase)) && !Regex.IsMatch(p.ParameterName, "^[sp]$", RegexOptions.IgnoreCase)) return false;
            // "ForEach-Object Delete" would call Delete.
            bool each = Regex.IsMatch(name, "^(?:ForEach-Object|foreach|%)$", RegexOptions.IgnoreCase);
            return !each || c.CommandElements.Skip(1).All(e => e is ScriptBlockExpressionAst || e is CommandParameterAst && Regex.IsMatch(((CommandParameterAst)e).ParameterName, "^(?:Process|Begin|End)$", RegexOptions.IgnoreCase));
        }

        static bool Constant(CommandElementAst name, HashSet<string> known)
        {
            var text = name as StringConstantExpressionAst;
            return text != null && known.Contains(text.Value);
        }
    }
}
