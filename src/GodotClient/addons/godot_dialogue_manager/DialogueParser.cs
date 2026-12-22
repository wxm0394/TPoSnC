using System;
using System.Collections.Generic;
using System.IO;

namespace SilverCopper.GodotClient.Addons.DialogueManager;

public sealed class DialogueOption
{
    public string Text { get; set; } = "";
    public string TargetNode { get; set; } = "";
    public string ActionCommand { get; set; } = "";
    public string ActionArg { get; set; } = "";
}

public sealed class DialogueNode
{
    public string Id { get; set; } = "";
    public string Speaker { get; set; } = "";
    public string Text { get; set; } = "";
    public List<DialogueOption> Options { get; } = new();
    public string NextNode { get; set; } = "";
}

public sealed class DialogueDialogue
{
    public Dictionary<string, DialogueNode> Nodes { get; } = new();
    public string StartNodeId { get; set; } = "start";
}

public static class DialogueParser
{
    public static DialogueDialogue ParseText(string text)
    {
        var dialogue = new DialogueDialogue();
        using var reader = new StringReader(text);
        
        string? line;
        DialogueNode? currentNode = null;
        string? firstNodeId = null;

        while ((line = reader.ReadLine()) != null)
        {
            var trimmed = line.Trim();
            if (string.IsNullOrWhiteSpace(trimmed) || trimmed.StartsWith("#"))
                continue;

            if (trimmed.StartsWith("~ "))
            {
                var nodeId = trimmed.Substring(2).Trim();
                currentNode = new DialogueNode { Id = nodeId };
                dialogue.Nodes[nodeId] = currentNode;
                if (firstNodeId == null)
                {
                    firstNodeId = nodeId;
                    dialogue.StartNodeId = nodeId;
                }
                continue;
            }

            if (currentNode == null)
            {
                currentNode = new DialogueNode { Id = "start" };
                dialogue.Nodes["start"] = currentNode;
                firstNodeId = "start";
                dialogue.StartNodeId = "start";
            }

            if (trimmed.StartsWith("- "))
            {
                // Option line: "- Choice text => target_node" or "- Choice text [command:arg] => target_node"
                var optContent = trimmed.Substring(2).Trim();
                var opt = new DialogueOption();

                int arrowIdx = optContent.IndexOf("=>", StringComparison.Ordinal);
                if (arrowIdx >= 0)
                {
                    opt.TargetNode = optContent.Substring(arrowIdx + 2).Trim();
                    optContent = optContent.Substring(0, arrowIdx).Trim();
                }

                int bracketStart = optContent.IndexOf('[');
                int bracketEnd = optContent.IndexOf(']');
                if (bracketStart >= 0 && bracketEnd > bracketStart)
                {
                    var cmdStr = optContent.Substring(bracketStart + 1, bracketEnd - bracketStart - 1).Trim();
                    optContent = optContent.Substring(0, bracketStart).Trim();

                    int colonIdx = cmdStr.IndexOf(':');
                    if (colonIdx >= 0)
                    {
                        opt.ActionCommand = cmdStr.Substring(0, colonIdx).Trim();
                        opt.ActionArg = cmdStr.Substring(colonIdx + 1).Trim();
                    }
                    else
                    {
                        opt.ActionCommand = cmdStr;
                    }
                }

                opt.Text = optContent;
                currentNode.Options.Add(opt);
            }
            else if (trimmed.StartsWith("=> "))
            {
                currentNode.NextNode = trimmed.Substring(3).Trim();
            }
            else if (trimmed.Contains(":") && !trimmed.StartsWith("http"))
            {
                int colonIdx = trimmed.IndexOf(':');
                currentNode.Speaker = trimmed.Substring(0, colonIdx).Trim();
                var bodyText = trimmed.Substring(colonIdx + 1).Trim();
                if (string.IsNullOrEmpty(currentNode.Text))
                    currentNode.Text = bodyText;
                else
                    currentNode.Text += "\n" + bodyText;
            }
            else
            {
                if (string.IsNullOrEmpty(currentNode.Text))
                    currentNode.Text = trimmed;
                else
                    currentNode.Text += "\n" + trimmed;
            }
        }

        return dialogue;
    }
}
